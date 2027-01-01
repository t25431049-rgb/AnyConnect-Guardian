#if TEST
using System;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Win32;

namespace AcRescue {
partial class Tests {
    static InstallEvidence ValidEvidence(){
        return new InstallEvidence{Registered=true,Package=true,AgentSigned=true,UiSigned=true,Proven=31,Identity="test catalog"};
    }
    static void RepairTests(){
        Seed();var clean=Read();
        var normal=Snapshot.From(clean,false,63);
        var older=Snapshot.From(clean,false,63);older.Created=normal.Created.AddHours(-2);
        var undo=Snapshot.From(clean,true,63);undo.Created=normal.Created.AddDays(1);
        var other=Snapshot.From(clean,false,63);other.UI="5.1.1.1";other.Created=normal.Created.AddDays(2);
        var foreign=Snapshot.From(clean,false,63);foreign.Machine="other";
        var drift=Snapshot.From(clean,false,63);drift.Binary="other";
        var backups=new[]{older,undo,other,foreign,drift,normal};
        Good(Recovery.Latest(clean,backups)==normal,"一键恢复自动匹配最近的兼容正常快照");
        Good(Fails(()=>Recovery.Quick(clean,new[]{other,undo,foreign,drift})),"无兼容快照时拒绝一键恢复");
        Good(Recovery.Quick(clean,backups).Gate!="","无差异不请求写入");
        for(int i=0;i<5;i++)SystemStore.Write(i,clean.Fields[i],"-");
        SystemStore.Write(5,clean.Fields[5],"D:4");
        var broken=Read();
        var quick=Recovery.Quick(broken,backups);
        Good(quick.Eligible==63&&quick.Gate==""&&quick.Kind==RepairMode.Quick,"一键选择全部安全差异");
        Good(Fails(()=>quick.Apply(1,quick.Fingerprint(1))),"一键模式拒绝伪造子集");
        broken.Address=true;
        Good(Fails(()=>quick.Apply(63,quick.Fingerprint(63))),"在线禁止一键恢复");broken.Address=false;
        broken.AdapterExists=false;Good(quick.Gate!="","网卡缺失转入深度修复");broken.AdapterExists=true;
        var id=quick.Apply(63,quick.Fingerprint(63));
        Good(id.Undo&&id.Mask==63&&Read().Values.SequenceEqual(clean.Values),"一键恢复六项并验证操作前快照");
        var rev=new Plan(Read(),Vault.Load(id.ID));rev.Apply(63,rev.Fingerprint(63));
        Good(Read().Values.SequenceEqual(broken.Values),"一键恢复可撤回");
        var proof=ValidEvidence();
        Good(Fails(()=>Recovery.Smart(clean,proof,true)),"无缺失时智能修复零写入");
        foreach(string flag in new[]{"Registered","Package","AgentSigned","UiSigned","Updating"}){
            var invalid=ValidEvidence();
            typeof(InstallEvidence).GetField(flag,System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).SetValue(invalid,flag=="Updating");
            Good(Fails(()=>Recovery.Smart(broken,invalid,true)),"智能修复拦截 "+flag+" 状态异常");
        }
        Good(Fails(()=>Recovery.Smart(broken,proof,false)),"权限异常拒绝无备份修复");
        proof.Proven=0;
        Good(Fails(()=>Recovery.Smart(broken,proof,true)),"无安装证据拒绝重建");
        proof.Proven=1|4;
        var partialPlan=Recovery.Smart(broken,proof,true);
        Good(partialPlan.Eligible==5&&partialPlan.Diff==5,"仅重建安装记录证实的子集");
        proof.Proven=31;
        var smartPlan=Recovery.Smart(broken,proof,true);
        Good(smartPlan.Eligible==31&&smartPlan.Gate==""&&smartPlan.Target.Values[5]=="D:4","智能修复不写服务启动方式");
        Good(Fails(()=>smartPlan.Apply(63,smartPlan.Fingerprint(63))),"智能修复拒绝额外写入");
        var again=Recovery.Smart(Read(),ValidEvidence(),true);
        Good(again.Fingerprint(31)==smartPlan.Fingerprint(31),"提升权限后可独立复算同一方案");
        var changed=ValidEvidence();changed.Identity="other package";
        Good(Fails(()=>Recovery.Smart(Read(),changed,true).Apply(31,smartPlan.Fingerprint(31))),"拒绝安装来源在预览后变动");
        var online=Read();online.Offline=false;
        Good(Recovery.Smart(online,proof,true).Gate!="","在线拒绝智能修复");
        var damaged=Read();damaged.ServicePresent=false;
        Good(Fails(()=>Recovery.Smart(damaged,proof,true)),"服务丢失转入深度修复");
        SystemStore.FailAt=3;
        Good(Fails(()=>smartPlan.Apply(31,smartPlan.Fingerprint(31)))&&Read().Values.SequenceEqual(broken.Values),"智能修复中途失败正确回退");
        var before=Directory.GetFiles(Vault.Folder,"*.acv");
        var snap=smartPlan.Apply(31,smartPlan.Fingerprint(31));
        var files=Directory.GetFiles(Vault.Folder,"*.acv").Except(before).ToArray();
        Good(files.Length==1&&Vault.Load(snap.ID).Undo&&snap.Mask==31,"只保存操作前快照，绝不伪造健康备份");
        Good(Read().Values.Take(5).SequenceEqual(clean.Values.Take(5))&&Read().Values[5]=="D:4","无备份智能重建五项");
        var revert=new Plan(Read(),Vault.Load(snap.ID));revert.Apply(31,revert.Fingerprint(31));
        Good(Read().Values.SequenceEqual(broken.Values),"智能修复可撤回");
        SystemStore.Write(1,clean.Fields[1],"S:off");
        SystemStore.Write(3,clean.Fields[3],"S:nonstandard");
        var gaps=Recovery.Smart(Read(),proof,true);
        Good(gaps.Eligible==21,"智能修复保留已存在的不同值和未知路径");
        SystemStore.Write(0,clean.Fields[0],"D:0");
        Good(Fails(()=>gaps.Apply(21,gaps.Fingerprint(21)))&&Read().Values[0]=="D:0","不覆盖并发补入值");
        Seed();
        using(var product=Registry.CurrentUser.OpenSubKey(SystemStore.TestRoot+@"\"+Config.Product,true)){product.DeleteSubKeyTree("UI");}
        var missingKey=Recovery.Smart(Read(),proof,true);
        missingKey.Apply(24,missingKey.Fingerprint(24));
        Good(Read().Values.SequenceEqual(clean.Values),"无备份修复缺失的 UI 两级子键");
        Good(InstallEvidence.MatchRow(new[]{"-1",@"Software\Cisco\[ProductDirectory]","VPNClientInstalled","#1",""},clean.UI)==1,"核对安装标记语义");
        Good(InstallEvidence.MatchRow(new[]{"1",Config.Product,"Full Install","on",""},clean.UI)==0,"拒绝用户根安装记录");
        Good(InstallEvidence.MatchRow(new[]{"2",Config.Product,"InstallPathWithSlash","[OTHER]",""},clean.UI)==0,"拒绝其他路径属性");
        Good(InstallEvidence.MatchRow(new[]{"2",Config.Product+@"\UI","ExePath","C:\\unknown.exe",""},clean.UI)==0,"不采用任意 MSI 程序路径");
        Good(InstallEvidence.MatchRow(new[]{"2",Config.Product+@"\UI\Setup","Version","0.0.0.0",""},clean.UI)==0,"拒绝不匹配的 UI 版本");
        var acl=new RegistrySecurity();
        acl.AddAccessRule(new RegistryAccessRule(new SecurityIdentifier("S-1-5-32-545"),RegistryRights.ReadKey,AccessControlType.Allow));
        Good(!InstallEvidence.BroadWrite(acl),"普通用户只读权限通过");
        acl.AddAccessRule(new RegistryAccessRule(new SecurityIdentifier("S-1-1-0"),RegistryRights.SetValue,AccessControlType.Allow));
        Good(InstallEvidence.BroadWrite(acl),"识别宽泛写权限");
        var report=new DeepScan{State=Read(),Evidence=ValidEvidence(),Acl=true,Device=DeviceCondition.Ready};
        Good(report.Rows().Length==7&&report.Rows().All(row=>row.OK)&&!report.CanStart,"深度检查七组，运行中的服务不可重复启动");
        report.State.Running=false;
        Good(report.CanStart,"仅允许按预期注册且已停止的服务");
        var stamp=report.StartFingerprint();
        report.CheckStart(stamp);
        report.State.Binary="changed";
        Good(Fails(()=>report.CheckStart(stamp)),"再次确认时核对文件指纹");
        report.State=Read();report.State.Running=false;
        report.Device=DeviceCondition.Error;
        Good(!report.CanStart&&!report.AdapterOK,"设备错误阻止服务操作");
        report.Device=DeviceCondition.Unknown;Good(!report.CanStart,"未知网卡状态阻止操作");
        report.Device=DeviceCondition.Ready;report.Acl=false;
        Good(!report.CanStart,"权限异常阻止服务操作");
        report.Acl=true;report.State.Values[6]="E:unknown";
        Good(!report.AgentOK&&!report.CanStart,"不启动路径异常的服务");
        report.State=Read();report.State.Running=false;report.State.DriverOk=false;
        Good(!report.DriversOK&&!report.CanStart,"驱动异常阻止服务操作");
        report.State=Read();report.State.Running=false;report.State.Offline=false;
        Good(!report.CanStart,"在线状态禁止服务操作");
        report.State.Offline=true;report.Evidence.AgentSigned=false;
        Good(!report.FilesOK&&!report.CanStart,"服务签名异常禁止服务操作");
        report.Evidence=ValidEvidence();report.Evidence.Restricted=true;
        Good(report.Maintenance.Contains("IT"),"标记厂商未开放修复入口");
        Good(Fails(()=>RepairActions.StartAgent(stamp)),"测试版禁止真实服务操作");
    }
}
}
#endif
