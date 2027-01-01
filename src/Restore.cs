using System;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.ServiceProcess;

namespace AcRescue {
internal sealed class Plan {
    internal readonly Live Now;
    internal readonly Snapshot Target;
    internal int Diff, Eligible;
    internal readonly RepairMode Kind;
    internal Plan(Live s,Snapshot b,RepairMode kind=RepairMode.Selected){
        Kind=kind;
        Now=s;Target=b;
        if(b==null)return;
        for(int i=0;i<Config.Count;i++){
            if(!Includes(b.Mask,i)||Config.Same(s.Values[i],b.Values[i]))continue;
            Diff|=1<<i;
            if(Why(i)=="")Eligible|=1<<i;
        }
    }
    internal static bool Includes(int m,int i){return (m&(1<<i))!=0;}
    internal static int Number(int m){return Enumerable.Range(0,Config.Count).Count(i=>Includes(m,i));}
    internal string Why(int i){
        var s=Now;var b=Target;
        if(i<0||i>=Config.Count||b==null||!Includes(b.Mask,i))return Lang.T("不在恢复范围内","Outside restore scope");
        if(s.Values[i]=="!")return Lang.T("无法读取原值","Cannot read previous value");
        if(Kind==RepairMode.Smart&&(i>=Config.Start||!Config.Missing(s.Values[i])||b.Undo))
            return Lang.T("智能修复仅补齐已核实的缺失值","Smart repair fills only verified missing values");
        if(i==Config.Start && (!Config.AllowedUndo(i,s.Values[i],s.Fields[i])||s.ScmStart!=s.Values[i]))return Lang.T("服务启动值损坏或与服务管理器不一致","Invalid service start setting or Service Control Manager mismatch");
        if(b.Undo){
            if(!Config.AllowedUndo(i,b.Values[i],s.Fields[i]))return Lang.T("不允许写回未知旧路径或异常旧值","Unknown paths and abnormal values cannot be restored");
            if(s.Values[i]!=s.Fields[i].Expected && !Config.AllowedUndo(i,s.Values[i],s.Fields[i]))return Lang.T("当前值已有其他变化","The current value has changed again");
        }else if(b.Values[i]!=s.Fields[i].Expected)return Lang.T("目标值不符合安装方案","Target value conflicts with installation profile");
        return "";
    }
    internal string Gate {
        get{
            if(Target==null)return Lang.T("还没有可用的备份。","No backup available.");
            if(!Target.Compatible(Now))return Lang.T("电脑、账户、客户端版本或程序文件发生变化，拒绝跨版本恢复。","Machine, account, version or files changed. Restore is blocked.");
            if(Diff==0)return Lang.T("可恢复项与所选备份一致，无需写入。","Restorable values match this backup. Nothing to write.");
            if(Now.Block!="")return Now.Block;
            if(Eligible==0)return Lang.T("差异超出安全写入范围。请查看注册表明细。","Differences are outside the allowed scope. Review the Registry tab.");
            if(Kind!=RepairMode.Selected&&!Now.AdapterExists)return Lang.T("未检测到虚拟网卡，请先查看深度修复。","Adapter not found. Open Deep repair first.");
            if(!Now.AdapterKnown || !Now.Offline || Now.Address)return Lang.T("请先在 Cisco 客户端主动断开 VPN，等待网卡离线后重新自检。","Disconnect Cisco VPN and wait for the adapter to go offline, then run checks again.");
            return "";
        }
    }
    internal string Describe(int i){
        Field f=Now.Fields[i];
        return f.Label+"    "+Config.Display(Now.Values[i],i,f)+"  →  "+Config.Display(Target.Values[i],i,f);
    }
    internal string Details(int mask){
        var sb=new StringBuilder();
        if(Kind==RepairMode.Smart){
            sb.AppendLine(Recovery.Title(Kind));
            sb.AppendLine(Lang.T("依据本机已签名的程序与 Windows Installer 记录。仅补齐下列缺失值。","Based on signed local files and Windows Installer records. Only the missing values below will be added."));
        }else{
            if(Kind==RepairMode.Quick)sb.AppendLine(Recovery.Title(Kind));
            sb.AppendLine(Target.ToString());
            if(Kind==RepairMode.Quick&&Diff!=Eligible)sb.AppendLine(Lang.T("部分差异超出安全范围，已跳过。","Some differences have been excluded for safety."));
        }
        sb.AppendLine();
        for(int i=0;i<Config.Count;i++)if(Includes(mask,i)){
            sb.AppendLine(Describe(i));
            sb.AppendLine(Now.Fields[i].Address);
            if(!Config.AllowedUndo(i,Now.Values[i],Now.Fields[i]))sb.AppendLine(Lang.T("注意：旧值异常，事后无法通过界面重新写入它。","This unusual previous value cannot be restored later via the UI."));
            sb.AppendLine();
        }
        if(Target.Undo)sb.AppendLine(Lang.T("这是操作前快照，可能移除原来不存在的值或恢复被禁用的服务状态。","Undo may remove values previously absent or return the service to Disabled."));
        if(!Now.AdapterExists)sb.AppendLine(Lang.T("未检测到虚拟网卡。请确认 VPN 已断开。","No adapter detected. Please confirm the VPN is disconnected."));
        sb.AppendLine(Lang.T("已确认 VPN 断开，且没有正在进行的安装或升级？","Is the VPN disconnected and are installations and updates complete?"));
        sb.Append(Lang.T("将先保存操作前快照，再写入所选值并回读。不重启服务或电脑。","Selected values will be backed up, restored and verified. No restart will be performed."));
        return sb.ToString();
    }
    internal string Fingerprint(int mask){
        string data=String.Join("/",Now.Values.Select(Config.Hash));
        return Config.Hash(Kind+"|"+Convert.ToBase64String(Target.Encode())+"|"+Now.Machine+"|"+Now.Binary+"|"+data+"|"+Now.ScmStart+"|"+mask);
    }
    internal void Check(int mask,string fingerprint){
        Config.Need(Gate=="",Gate);
        Config.Need(mask>0 && (mask&Eligible)==mask && (Kind==RepairMode.Selected||mask==Eligible),Lang.T("选择的项目已变更，请重新自检。","Your selection has changed. Run checks again."));
        Config.Need(Fingerprint(mask)==fingerprint,Lang.T("预览后的数据有变化，未执行。请重新自检。","Data changed since the preview. No changes made. Run checks again."));
    }
    static void Verify(int i,Field f,string expected){
        Config.Need(Config.Same(SystemStore.Read(f),expected),f.Label+Lang.T(" 回读不匹配。"," failed verification."));
#if !TEST
        if(i==Config.Start){
            using(var svc=new ServiceController("csc_vpnagent"))
                Config.Need("D:"+(int)svc.StartType==expected,Lang.T("服务管理器回读不一致。","Service Control Manager verification failed."));
        }
#endif
    }
    internal Snapshot Apply(int mask,string digest) {
        Check(mask,digest);
#if !TEST
        Config.Need(Config.Admin,Lang.T("需要同一账户的管理员权限。","Elevate using this Windows account."));
#endif
        var before=Vault.Save(Now,true,mask);
        var touched=new Stack<int>();
        try{
            for(int i=0;i<Config.Count;i++){
                if(!Includes(mask,i))continue;
                var f=Now.Fields[i];
                Verify(i,f,Now.Values[i]);
                touched.Push(i);
                SystemStore.Write(i,f,Target.Values[i]);
                Verify(i,f,Target.Values[i]);
            }
            for(int i=0;i<Config.Count;i++)if(Includes(mask,i))Verify(i,Now.Fields[i],Target.Values[i]);
            return before;
        } catch(Exception ex) {
            var failed=new List<string>();
            while(touched.Count>0){
                int i=touched.Pop(); var f=Now.Fields[i];
                try{
                    string v=SystemStore.Read(f);
                    if(!Config.Same(v,Now.Values[i])){
                        // Never overwrite a concurrent third-party change during rollback.
                        Config.Need(Config.Same(v,Target.Values[i]),Lang.T("检测到并发修改","Concurrent change detected"));
                        SystemStore.Write(i,f,Now.Values[i]);
                    }
                    Verify(i,f,Now.Values[i]);
                }catch{failed.Add(f.Label);}
            }
            string result=failed.Count==0?Lang.T("已核对本次触及的值与操作前一致。","Affected values match their pre-restore state."):Lang.T("未能完整回退，请检查：","Rollback incomplete. Check ")+String.Join(Lang.T("、",", "),failed);
            throw new InvalidOperationException(Lang.T("恢复中止。","Restore stopped. ")+ex.Message+"\r\n"+result+Lang.T("\r\n操作前快照 ","\r\nPre-restore snapshot ")+before.ID);
        }
    }
}
}
