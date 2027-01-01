using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Diagnostics.Eventing.Reader;
using System.Collections.Generic;
using System.Xml;
using Microsoft.Win32;
namespace AcRescue {
internal sealed class Diagnosis {
    internal Live State;
    internal List<Snapshot> Backups=new List<Snapshot>();
    internal int Bad,AlertCount,RedirectCount,PortalCount,Scanned;
    internal DateTime Time=DateTime.Now,Alert,Portal,Connected,Redirect;
    internal string VaultError="",LogError="",Proxy=Lang.T("读取失败","Unavailable"),Profile=Lang.T("无法读取","Unreadable");
    internal List<string> Events=new List<string>();
    internal static Diagnosis Scan(){
        var d=new Diagnosis();d.State=Live.Capture();
        try{d.Backups=Vault.List(d.State,out d.Bad);}catch{d.VaultError=Lang.T("无法读取备份目录。","Cannot read the backup folder.");}
        d.ReadEvents();
        try{
            using(var k=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings")){
                bool on=Convert.ToInt32(k.GetValue("ProxyEnable",0))==1, pac=!String.IsNullOrWhiteSpace(k.GetValue("AutoConfigURL","") as string);
                d.Proxy=Lang.T("手动代理","Manual proxy ")+(on?Lang.T("已启用","on"):Lang.T("未启用","off"))+Lang.T("，",", ")+(pac?Lang.T("已配置","configured"):Lang.T("未配置","no"))+Lang.T("自动脚本地址"," PAC URL");
            }
        }catch{}
        try{
            string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),@"Cisco\Cisco Secure Client\VPN\Profile");
            int good=0,other=0,bad=0;
            foreach(string p in Directory.GetFiles(folder,"*.xml")){
                var options=new XmlReaderSettings {DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=4000000};
                try{using(var reader=XmlReader.Create(p,options)){
                    reader.MoveToContent(); bool vpn=reader.LocalName=="AnyConnectProfile";
                    while(reader.Read()){}
                    if(vpn)good++;else other++;
                }}catch{bad++;}
            }
            d.Profile=String.Format(Lang.T("VPN 配置 {0} 份，其他 XML {1} 份，无法解析 {2} 份","VPN {0}   /   Other XML {1}   /   Unreadable {2}"),good,other,bad);
        }catch{}
        return d;
    }
    internal void ReadEvents(){
        try{
            string query="*[System[(EventID=2 or EventID=2087 or EventID=3021 or EventID=2009 or EventID=2010)]]";
            var source=new EventLogQuery("Cisco Secure Client - AnyConnect VPN",PathType.LogName,query){ReverseDirection=true};
            var seen=new HashSet<string>();
            using(var reader=new EventLogReader(source)){
                while(Scanned<6000){
                    using(var e=reader.ReadEvent()){
                        if(e==null)break;
                        Scanned++;
                        string m=String.Join("\n",e.Properties.Select(x=>x.Value as string ?? ""));
                        if(m=="")continue;
                        var t=e.TimeCreated.GetValueOrDefault();
                        string code=null;
                        if(e.Id==3021 && (m.Contains("运营商限制")||m.IndexOf("service provider in your current location",StringComparison.OrdinalIgnoreCase)>=0)){
                            code=Lang.T("出现“运营商限制”提示","Service provider warning");AlertCount++;if(t>Alert)Alert=t;
                        }else if(e.Id==3021 && (m.Contains("已连接到")||m.IndexOf("user: Connected to ",StringComparison.OrdinalIgnoreCase)>=0)){
                            code=Lang.T("客户端报告已连接","Client reported connected");if(t>Connected)Connected=t;
                        }else if(m.IndexOf("resulted in a redirect",StringComparison.OrdinalIgnoreCase)>=0){
                            code=Lang.T("HTTP 联网探测被重定向","HTTP probe redirected");RedirectCount++;if(t>Redirect)Redirect=t;
                        }else if(m.IndexOf("Captive portal detected",StringComparison.OrdinalIgnoreCase)>=0){
                            code=Lang.T("检测到网络认证门户","Captive portal detected");PortalCount++;if(t>Portal)Portal=t;
                        }else if(m.Contains("Termination reason code 16:"))code=Lang.T("未能完成网关连接（代码 16）","Gateway connection incomplete (16)");
                        else if(m.Contains("Termination reason code 6:"))code=Lang.T("客户端收到用户断开请求（代码 6）","Disconnect requested by user (6)");
                        else if(m.Contains("Termination reason code 9:"))code=Lang.T("系统关机（代码 9）","System shutdown (9)");
                        else if(m.Contains("SOCKETTRANSPORT_ERROR_CONNECT_TIMEOUT"))code=Lang.T("网络连接尝试超时","Connection timed out");
                        else if(m.Contains("NETENVIRONMENT_ERROR_PROBE_INCOMPLETE"))code=Lang.T("联网探测未完成","Network probe incomplete");
                        if(code!=null){
                            string line=t.ToString("yyyy-MM-dd  HH:mm:ss")+"    "+code;
                            if(seen.Add(line)&&Events.Count<100)Events.Add(line);
                        }
                    }
                }
            }
        }catch{LogError=Lang.T("无法完整读取 Cisco 事件日志，不能据此排除网络问题。","Cisco event log incomplete. Network issues cannot be ruled out.");}
    }
    internal string Headline(Plan p){
        var s=State;
        if(s.Block!="")return s.Block;
        if(p.Target!=null && !p.Target.Compatible(s))return Lang.T("所选备份与本机版本或文件不一致，已禁止恢复。","Client version or files differ from this backup. Restore is blocked.");
        if(p.Target!=null && p.Diff>0)return String.Format(Lang.T("有 {0} 项与所选快照不同。请核对差异，再决定是否写回。","{0} restorable values differ. Check each change before applying."),Plan.Number(p.Diff));
        if(!s.Running)return Lang.T("VPN Agent 当前未运行。先检查服务和安装状态。","VPN Agent is not running. Check the installation and service.");
        if(s.BackupBlock!="")return s.BackupBlock;
        if(Portal>Connected||Alert>Connected)return Lang.T("发现网络认证门户线索。先检查网络登录，再重试连接。","Possible captive portal. Confirm network sign-in, then retry Cisco.");
        if(p.Target==null)return Lang.T("未找到匹配备份。请在确认 VPN 可正常连接时建立备份。","No matching backup. Save one when the VPN is working.");
        if(p.Target.Undo)return Lang.T("正在查看操作前快照。请切换到正常备份核对完整状态。","Viewing a pre-restore snapshot. Select a normal backup for a full check.");
        if(Watch(p)>0)return Lang.T("可恢复项一致，另有只读项变化。请核对注册表明细。","Restorable values match, but read-only items changed. Review the Registry tab.");
        return Lang.T("所查配置与备份一致，无需恢复注册表。","Checked values match the backup. No restore needed.");
    }
    internal int Watch(Plan p){
        if(p.Target==null)return 0;
        return Enumerable.Range(Config.Count,State.Fields.Length-Config.Count).Count(i=>!Config.Same(State.Values[i],p.Target.Values[i]));
    }
    internal static string When(DateTime t){return t==default(DateTime)?Lang.T("未见记录","No record"):t.ToString("yyyy-MM-dd HH:mm:ss");}
    internal string Summary(Plan p) {
        var b=new StringBuilder();
        if(VaultError!="")b.AppendLine(VaultError);
        if(Bad>0)b.AppendLine(Lang.T("有 ","Skipped ")+Bad+Lang.T(" 个备份不可用，已忽略。"," unavailable backups."));
        if(p.Target!=null){
            b.AppendFormat(Lang.T("本次对比   {0}    ·    只读项差异 {1} 处\r\n","Reference   {0}    ·    Read-only differences {1}\r\n"),p.Target,Watch(p));
            if(p.Diff!=0)b.AppendLine(p.Gate==""?Lang.T("请在“预览恢复”里确认每一处修改。","Confirm each change in Preview restore."):p.Gate);
        }
        b.AppendLine(Lang.T("客户端       VPN Agent ","Client       VPN Agent ")+(State.Version==""?Lang.T("未找到","Not found"):State.Version)+Lang.T("    /    界面 ","    /    UI ")+(State.UI==""?Lang.T("未找到","Not found"):State.UI));
        b.AppendLine(Lang.T("驱动状态   ","Drivers    \u0020")+State.DriverStatus);
        b.AppendLine(Lang.T("配置检查   ","Profiles    \u0020")+Profile);
        b.AppendLine(Lang.T("系统代理   ","Proxy    \u0020")+Proxy);
        b.AppendLine().AppendLine(Lang.T("遇到“运营商限制”弹窗时","If a service provider alert appears"));
        if(LogError!="")b.AppendLine(LogError);
        if(AlertCount+PortalCount>0){
            b.AppendLine(Lang.T("最近提示   ","Last alert   \u0020")+When(Alert)+Lang.T("    ·    最近检测到门户   ","    ·    Last portal   \u0020")+When(Portal));
            if(Connected>Alert && Connected>Portal)b.AppendLine(Lang.T("后续记录   ","Follow-up   \u0020")+When(Connected)+Lang.T("  客户端报告已连接。","  Client reported connected."));
        }
        b.AppendLine(Lang.T("先点“打开联网检测页”。若出现认证页面，请核对所在机构或运营商的官方域名和 HTTPS 证书。","Use Test connection. Verify the domain and HTTPS certificate before signing in to a portal."));
        b.AppendLine(Lang.T("确认联网后回到 Cisco 重试。若仍失败，可换热点对比，保留事件时间让网络管理员核查。","Confirm network sign-in, retry Cisco and compare on a mobile hotspot. Save the event times for support."));
        b.AppendLine(Lang.T("这类提示本身无法证明注册表损坏。网卡有地址也不保证内网资源可用。","A warning alone does not prove registry damage. An IP address does not guarantee internal network access."));
        return b.ToString();
    }
    internal string History(){
        var b=new StringBuilder();
        if(LogError!="")b.AppendLine(LogError);
        b.AppendFormat(Lang.T("已读 {0} 条相关事件    ·    运营商提示 {1} 条    ·    门户检测 {2} 条    ·    探测重定向 {3} 条\r\n","Read {0} events   ·   ISP alerts {1}   ·   Portal detections {2}   ·   Redirects {3}\r\n"),Scanned,AlertCount,PortalCount,RedirectCount);
        b.AppendLine(Lang.T("同一次连接可能产生多条记录。以下按秒合并相同提示，最多显示 100 条。","A connection may produce several entries. Matching events in the same second are grouped. Limit 100 rows.")).AppendLine();
        foreach(string e in Events)b.AppendLine(e);
        if(Events.Count==0)b.AppendLine(Lang.T("未读到匹配的网络记录。","No matching network events found."));
        return b.ToString();
    }
    internal string Report(Plan p){
        var text=new StringBuilder(Lang.T("AnyConnect 守护者自检报告    ","AnyConnect Guardian report   \u0020")+Time.ToString("yyyy-MM-dd HH:mm:ss")+"\r\n");
        text.AppendLine(Headline(p)).AppendLine("Agent "+State.AgentStatus+Lang.T("    /    虚拟网卡 ","    /    Adapter ")+State.AdapterText);
        text.AppendLine(Summary(p)).AppendLine(Lang.T("注册表核对    当前值  /  参照值","Registry    Current  /  Reference"));
        for(int i=0;i<State.Fields.Length;i++){
            var f=State.Fields[i];string v=p.Target==null?f.Expected:p.Target.Values[i];
            string delta=v==null?Lang.T("无参照","None"):Config.Same(State.Values[i],v)?Lang.T("一致","Match"):Lang.T("有差异","Changed");
            text.AppendLine((i<Config.Count?Lang.T("[可恢复] ","[Restore] "):Lang.T("[只读] ","[Read only] "))+f.Label+"    "+delta);
            text.AppendLine(f.Address);
            text.AppendLine(Config.Display(State.Values[i],i,f)+"    /    "+Config.Display(v,i,f)).AppendLine();
        }
        return text.AppendLine(History()).ToString();
    }
}
}
