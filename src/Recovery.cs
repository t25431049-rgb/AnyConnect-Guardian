using System;
using System.Linq;
using System.Management;
using System.ServiceProcess;
using System.Text;
using System.Collections.Generic;
namespace AcRescue {
internal enum RepairMode { Selected, Quick, Smart }

internal static class Recovery {
    internal static Snapshot Latest(Live s,IEnumerable<Snapshot> backups){
        return backups.Where(b=>b!=null && !b.Undo && b.Mask==Config.All && b.Compatible(s))
            .OrderByDescending(b=>b.Created).ThenBy(b=>b.ID,StringComparer.Ordinal).FirstOrDefault();
    }
    internal static Plan Quick(Live s,IEnumerable<Snapshot> backups){
        var target=Latest(s,backups);
        Config.Need(target!=null,Lang.T("没有匹配的正常备份。可用智能修复检查缺失项，或用深度修复排查安装问题。","No compatible healthy backup. Check missing values with Smart repair or inspect the installation with Deep repair."));
        return new Plan(s,target,RepairMode.Quick);
    }
    internal static Plan Smart(Live s,InstallEvidence ev,bool acl){
        Config.Need(s.Block=="",s.Block);
        Config.Need(!ev.Updating,Lang.T("请等待安装或升级完成。","Wait for installation or upgrade to finish."));
        Config.Need(acl&&ev.AgentSigned&&ev.UiSigned&&ev.Registered&&ev.Package&&ev.Identity!="",
            Lang.T("签名、安装记录或权限无法核实。请打开深度修复。","Signatures, installer records or permissions could not be verified. Open Deep repair."));
        int missing=0;
        for(int i=0;i<Config.Start;i++)if(Config.Missing(s.Values[i]))missing|=1<<i;
        int fill=missing&ev.Proven;
        Config.Need(missing!=0,Lang.T("5 个安装与界面值均已存在。智能修复只补缺失项。已有值异常时请使用兼容备份或深度修复。","All five installation and UI values exist. Smart repair only fills gaps. Use a compatible backup or Deep repair for incorrect existing values."));
        Config.Need(fill!=0,Lang.T("安装记录无法证明缺失项应有的值，未写入。","No missing value is confirmed by the installed components. No changes made."));
        // Deterministic in-memory target, rebuilt after elevation and on confirmation.
        // It is never stored as a healthy backup. Only the actual before-image is saved.
        var target=Snapshot.From(s,false,fill);
        target.ID=Config.Hash("Guardian/Smart/"+ev.Identity).Substring(0,32);
        target.Created=new DateTime(0,DateTimeKind.Utc);
        for(int i=0;i<Config.Start;i++)if(Plan.Includes(fill,i))target.Values[i]=s.Fields[i].Expected;
        return new Plan(s,target,RepairMode.Smart);
    }
    internal static Plan Prepare(RepairMode mode,string selected){
        var s=Live.Capture();
        if(mode==RepairMode.Selected)return new Plan(s,Vault.Load(selected));
        int absent;
        bool acl=InstallEvidence.AclOk(s,out absent);
        Config.Need(acl,Lang.T("权限检查未通过，请查看深度修复。","Registry access checks failed. Open Deep repair."));
        Config.Need(!InstallEvidence.Installing(s),Lang.T("检测到安装、升级或未完成的更新。请稍后重试。","An installation or update appears to be in progress. Try again later."));
        if(mode==RepairMode.Smart)return Smart(s,InstallEvidence.Read(s),acl);
        int skipped;
        return Quick(s,Vault.List(s,out skipped));
    }
    internal static string Title(RepairMode kind){
        return kind==RepairMode.Smart?Lang.T("无备份智能修复","Smart repair without a backup"):
            kind==RepairMode.Quick?Lang.T("一键恢复","One-click restore"):Lang.T("预览恢复","Preview restore");
    }
}

internal enum DeviceCondition { Ready, Missing, Error, Unknown }
internal sealed class DeepScan {
    internal Live State;
    internal InstallEvidence Evidence;
    internal DeviceCondition Device;
    internal bool Acl;
    internal int AbsentKeys;
    internal bool AgentOK {get{return State.ServicePresent&&State.ScmStart==State.Values[5]&&
        Enumerable.Range(5,7).All(i=>String.Equals(State.Values[i],State.Fields[i].Expected,StringComparison.OrdinalIgnoreCase))&&
        (State.Values[12]=="-"||State.Values[12]=="D:0");}}
    internal bool DriversOK {get{return State.DriverOk&&State.Binary!=""&&Enumerable.Range(13,8).All(i=>
        String.Equals(State.Values[i],State.Fields[i].Expected,StringComparison.OrdinalIgnoreCase));}}
    internal bool AdapterOK {get{return State.AdapterKnown&&State.AdapterExists&&Device==DeviceCondition.Ready;}}
    internal int Missing {get{
        int mask=0;
        for(int i=0;i<Config.Start;i++)if(Config.Missing(State.Values[i]))mask|=1<<i;
        return mask;
    }}
    internal bool FilesOK {get{return State.Binary!=""&&Evidence.AgentSigned&&Evidence.UiSigned;}}
    internal bool InstallationOK {get{return Evidence.Registered&&Evidence.Package&&!Evidence.Updating;}}
    internal bool SettingsOK {get{return Enumerable.Range(0,5).All(i=>State.Values[i]==State.Fields[i].Expected);}}
    internal bool CanStart {get{return !State.Running && State.Offline && !State.Address && State.Block=="" && AgentOK &&
        Acl && FilesOK && InstallationOK && SettingsOK && AdapterOK && DriversOK;}}
    internal string StartFingerprint(){return Config.Hash(State.Machine+"|"+State.Binary+"|"+String.Join("/",State.Values.Select(Config.Hash))+"|"+Evidence.Identity);}
    internal void CheckStart(string digest){
        Config.Need(CanStart&&StartFingerprint()==digest,Lang.T("服务或安装状态已变化，不启动服务。请重新检查。","Service or installation state changed. Run checks again before starting the service."));
    }
    internal static DeepScan Run(){
        var s=Live.Capture();
        int absent;
        var result=new DeepScan{State=s,Evidence=InstallEvidence.Read(s),Acl=InstallEvidence.AclOk(s,out absent),AbsentKeys=absent};
        result.Device=InspectDevice();
        return result;
    }
    static DeviceCondition InspectDevice(){
        try{
            using(var search=new ManagementObjectSearcher(@"root\CIMV2","SELECT ConfigManagerErrorCode FROM Win32_PnPEntity WHERE Service='vpnva'")){
                search.Options.Timeout=TimeSpan.FromSeconds(6);
                using(var items=search.Get()){
                    bool seen=false;
                    foreach(ManagementObject item in items)using(item){
                        object code=item["ConfigManagerErrorCode"];
                        if(code==null)return DeviceCondition.Unknown;
                        if(Convert.ToInt32(code)!=0)return DeviceCondition.Error;
                        seen=true;
                    }
                    return seen?DeviceCondition.Ready:DeviceCondition.Missing;
                }
            }
        }catch{return DeviceCondition.Unknown;}
    }
    internal string Advice {
        get{
            if(Evidence.Updating)return Lang.T("等待安装或更新完成后再复查。","Wait for installation or updates to finish, then rescan.");
            if(!Acl)return Lang.T("无法确认注册表权限。请让管理员检查访问控制，保留现有权限。","Ask IT to review registry access. Existing permissions are preserved.");
            if(!FilesOK||!DriversOK||!State.ServicePresent||!AdapterOK||!Evidence.Registered)
                return Lang.T("请核查下方异常。若复查后仍有问题，请联系学校 IT，使用其提供的 Cisco 安装包。","Review flagged items. If they persist, contact campus IT for the approved Cisco installer.");
            if(!AgentOK||(!SettingsOK&&Missing==0))
                return Lang.T("优先用匹配的正常备份恢复。无适用备份或服务配置异常时请联系 IT。","Use a matching backup first. Ask IT for help if unavailable or service registration is damaged.");
            if(Missing!=0)return Lang.T("有缺失项。优先一键恢复，无备份时可按安装记录补齐。","Values are missing. Restore first or use verified installer records without a backup.");
            if(CanStart)return Lang.T("VPN Agent 已停止。可在确认后启动已登记的服务。","VPN Agent is stopped. You can start the registered service after confirmation.");
            if(!Evidence.Package||Evidence.Proven!=31)return Lang.T("安装记录不完整，智能修复只处理已核实项。","Incomplete installer records. Smart repair only fills verified values.");
            if(!State.Running)return Lang.T("请先断开 VPN，再检查已停止的服务。","Disconnect VPN and check the stopped service again.");
            return Lang.T("当前检查未发现需要修复的项目。连接故障还可查看网络事件。","No repairs indicated. Check Events for connection issues.");
        }
    }
    internal sealed class Row {
        internal string Title,Detail;internal bool OK;
        internal Row(string name,bool ok,string detail){Title=name;OK=ok;Detail=detail;}
    }
    internal Row[] Rows(){
        string device=Device==DeviceCondition.Error?Lang.T("设备管理器报告错误","Device Manager reports an error"):
            Device==DeviceCondition.Unknown?Lang.T("设备状态不可读","Cannot read device status"):
            Device==DeviceCondition.Missing?Lang.T("未找到 vpnva 设备","vpnva device missing"):State.AdapterText;
        return new[]{
            new Row(Lang.T("程序签名","Signatures"),FilesOK,FilesOK?Lang.T("Agent 与界面程序通过 Cisco 签名核验","Cisco signatures verified for Agent and UI"):
                Lang.T("核查安装文件、版本与发布者","Check files, versions and publisher")),
            new Row(Lang.T("安装记录","Installer"),InstallationOK&&Evidence.Proven==31, !Evidence.Registered?Lang.T("未匹配已安装的 VPN 模块","No matching VPN installation"):
                Evidence.Updating?Lang.T("安装或更新状态待核查","Check update state"):Lang.T("已核实的安装值  ","Confirmed values  ")+Plan.Number(Evidence.Proven)+" / 5"),
            new Row(Lang.T("安装设置","Settings"),SettingsOK,Lang.T("缺失 ","Missing ")+Plan.Number(Missing)+Lang.T(" 项，其他差异 ","   ·   Other differences ")+
                Enumerable.Range(0,5).Count(i=>!Config.Missing(State.Values[i])&&State.Values[i]!=State.Fields[i].Expected)),
            new Row("VPN Agent",AgentOK&&State.Running,AgentOK?State.AgentStatus:Lang.T("检查服务注册、路径、账户及启动方式","Check service, path, account and start mode")),
            new Row(Lang.T("驱动注册","Drivers"),DriversOK,DriversOK?State.DriverStatus:Lang.T("检查 vpnva 和 acsock 文件、路径与启动配置","Check vpnva and acsock files, paths and start modes")),
            new Row(Lang.T("虚拟网卡","Adapter"),AdapterOK,device),
            new Row(Lang.T("注册表权限","Registry access"),Acl,Acl?Lang.T("未发现常见组宽泛写权限，缺失键 ","No broad group write grants found. Missing keys ")+AbsentKeys:
                Lang.T("无法读取，或常见组拥有过宽写权限","Access unavailable or broad group write grant"))
        };
    }
    internal string Maintenance {get{return Evidence.Restricted?
        Lang.T("此安装未开放“修复”和“更改”。请向学校 IT 获取匹配安装包。","Repair and Change are disabled for this installation. Ask IT for the matching package."):
        Lang.T("若系统提供“修复”或“更改”，可在程序和功能中操作。","Use Repair or Change in Programs and Features if available.");}}
    internal string Report(){
        var b=new StringBuilder(App.Name+Lang.T(" · 深度修复检查"," · Deep repair checks")).AppendLine();
        foreach(var r in Rows())b.AppendLine((r.OK?Lang.T("通过  ","OK  "):Lang.T("核查  ","Review  "))+r.Title+"    "+r.Detail);
        return b.AppendLine().AppendLine(Advice).AppendLine(Maintenance).ToString();
    }
}
}
