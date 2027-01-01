using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Xml.Linq;

namespace AcRescue {
internal enum TaskHealth {
    Missing, Disabled, Busy, Current, Migrated, SameVersion, Newer, Pending,
    Unrecognized, UnsafePackage, Elevated, Changed, Restored, Failed, Unavailable
}
internal sealed class TaskReport {
    internal readonly TaskHealth Health;
    internal readonly string Script;
    internal TaskReport(TaskHealth health,string path=null){Health=health;Script=path;}
    internal bool Warning {get{
        return Health!=TaskHealth.Current && Health!=TaskHealth.Migrated && Health!=TaskHealth.Missing &&
            Health!=TaskHealth.Disabled && Health!=TaskHealth.SameVersion;
    }}
    internal string Summary {
        get{
            switch(Health){
                case TaskHealth.Missing: return Lang.T("未配置自动备份","Auto backup is not configured");
                case TaskHealth.Disabled: return Lang.T("任务已停用，保持原状","Task disabled and left unchanged");
                case TaskHealth.Busy: return Lang.T("任务正在运行，稍后重试","Task busy. Will retry.");
                case TaskHealth.Current: return Lang.T("已启用 · 当前目录 · 事件 2039","Enabled · This folder · Event 2039");
                case TaskHealth.Migrated: return Lang.T("任务已迁移到当前目录 · 已验证","Moved to this folder and verified");
                case TaskHealth.SameVersion: return Lang.T("同版本任务沿用原目录","Same version · Using the original folder");
                case TaskHealth.Newer: return Lang.T("任务属于更新的 Guardian 版本","A newer Guardian version owns this task");
                case TaskHealth.Pending: return Lang.T("待更新路径，请重新打开新版","Reopen the new version to update the path");
                case TaskHealth.Unrecognized: return Lang.T("任务或脚本经过修改，未迁移","Unrecognized task or script. No changes.");
                case TaskHealth.UnsafePackage: return Lang.T("请核对新版文件和目录权限","Check the new files and folder permissions");
                case TaskHealth.Elevated: return Lang.T("请使用普通权限重新打开 Guardian","Reopen Guardian as a standard user");
                case TaskHealth.Changed: return Lang.T("任务已变动，请核查后重试","Task changed. Review it and retry.");
                case TaskHealth.Restored: return Lang.T("迁移失败，已恢复原任务","Migration failed. Original task restored.");
                case TaskHealth.Failed: return Lang.T("迁移未确认，请检查任务路径","Migration unconfirmed. Check the task path.");
                default: return Lang.T("暂时无法读取计划任务","Task Scheduler is unavailable");
            }
        }
    }
}

// Only the Windows implementation knows the task name. There is no API to
// create a task, change a different task, supply credentials or run a task.
internal sealed class TaskSnapshot {
    internal readonly string Xml;
    internal readonly int State;
    internal TaskSnapshot(string xml,int state){Xml=xml;State=state;}
}
internal interface IBackupSchedule {
    TaskSnapshot Read();
    string Update(string xml);
}
internal sealed class WindowsBackupSchedule : IBackupSchedule {
    readonly dynamic folder;
    internal WindowsBackupSchedule(){
        dynamic service=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
        service.Connect();
        folder=service.GetFolder(@"\");
    }
    public TaskSnapshot Read(){
        try{
            dynamic t=folder.GetTask(BackupTask.Name);
            return new TaskSnapshot((string)t.Xml,(int)t.State);
        }catch(COMException ex){
            if(ex.ErrorCode==unchecked((int)0x80070002))return null;
            throw;
        }
    }
    public string Update(string xml){
        const int UpdateExisting=4,InteractiveToken=3;
        dynamic result=folder.RegisterTask(BackupTask.Name,xml,UpdateExisting,null,null,InteractiveToken,null);
        return (string)result.Xml;
    }
}

internal static class BackupTask {
    internal const string Name="CampusVPNRescue - Back up after Cisco VPN connection";
    const string Args="-NoProfile -NonInteractive -File \"";
    const string Subscription="<QueryList><Query Id=\"0\" Path=\"Cisco Secure Client - AnyConnect VPN\"><Select Path=\"Cisco Secure Client - AnyConnect VPN\">*[System[EventID=2039]]</Select></Query></QueryList>";
    const string LegacyHash="C53EE6C88B9211452F5276CB8ED744E73A7751ECAD7046CBB834642C8FF7BB5D";
    const string V21Hash="31DAB22D860F7F266A469E026E1607B4326CD9AB1F33020DD738C680EC3A1F51";
    static readonly string[] Descriptions={
        "AnyConnect Guardian • Back up a new VPN version after Cisco event 2039. AnyConnect 守护者在新版首次连接后加密备份一次。",
        "Campus VPN Toolkit • Back up a new VPN version after Cisco event 2039. 每个新版本首次连接后加密备份一次。",
        "校园 VPN 自检工具。Cisco 记录 2039（已连接可传输数据）时检查新版本，按当前用户加密，保留原有备份。"
    };
    static readonly XNamespace Ns="http://schemas.microsoft.com/windows/2004/02/mit/task";
    internal static string Script {get{return Path.Combine(Path.GetDirectoryName(typeof(App).Assembly.Location),@"backup\EventBackup.ps1");}}
    internal static readonly string PowerShell=Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe");
    internal static TaskReport Last;
    internal static void OnLaunch(){Last=Check(true);}
    internal static TaskReport Inspect(){return Check(false);}
    static TaskReport Check(bool migrate){
        try{
            using(var identity=WindowsIdentity.GetCurrent()){
                return Evaluate(new WindowsBackupSchedule(),identity.User.Value,Script,App.Version,
                    Path.Combine(Lang.Folder,"TaskMigration"),migrate,Config.Admin);
            }
        }catch(Exception){return new TaskReport(TaskHealth.Unavailable);}
    }

    static bool Equal(string a,string b){return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
    static bool PlainPath(string path){
        if(String.IsNullOrWhiteSpace(path)||path.Length>=260||path.Length<4||!Char.IsLetter(path[0])||
            path[1]!=':'||path[2]!='\\'||path.Substring(2).IndexOf(':')>=0||
            path.IndexOfAny(new[]{'%','"','*','?','/','\r','\n'})>=0||path.Contains("$("))return false;
        if(!Equal(Path.GetFullPath(path),path)||path.Split('\\').Any(p=>p.EndsWith(".")||p.EndsWith(" ")))return false;
        return Equal(Path.GetFileName(path),"EventBackup.ps1");
    }
    static bool IsFixedUnlinked(string file){
        if(!PlainPath(file)||new DriveInfo(Path.GetPathRoot(file)).DriveType!=DriveType.Fixed)return false;
        for(string p=file;p!=null;p=Path.GetDirectoryName(p)){
            if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)return false;
        }
        return true;
    }
    // Avoid changing the task to a script replaceable by another standard user.
    static bool SharedWrite(FileSystemSecurity acl){
        const FileSystemRights changes=FileSystemRights.WriteData|FileSystemRights.AppendData|
            FileSystemRights.DeleteSubdirectoriesAndFiles|FileSystemRights.Delete|
            FileSystemRights.ChangePermissions|FileSystemRights.TakeOwnership;
        foreach(FileSystemAccessRule r in acl.GetAccessRules(true,true,typeof(SecurityIdentifier))){
            if(r.AccessControlType!=AccessControlType.Allow||(r.PropagationFlags&PropagationFlags.InheritOnly)!=0)continue;
            string s=r.IdentityReference.Value;
            if((s=="S-1-1-0"||s=="S-1-5-11"||s=="S-1-5-32-545")&&(r.FileSystemRights&changes)!=0)return true;
        }
        return false;
    }
    static string Digest(Stream stream){using(var h=SHA256.Create())return Config.Hex(h.ComputeHash(stream));}
    internal static string EmbeddedHash(){
        using(var source=typeof(App).Assembly.GetManifestResourceStream("Guardian.EventBackup.ps1"))return Digest(source);
    }
    static bool TrustedDestination(string file,FileStream stream){
        string backup=Path.GetDirectoryName(file),home=Path.GetDirectoryName(backup);
        string temp=Path.GetFullPath(Path.GetTempPath()).TrimEnd('\\')+"\\";
        return Equal(Path.GetFileName(backup),"backup") && !file.StartsWith(temp,StringComparison.OrdinalIgnoreCase)
            && stream.Length<524288 && Digest(stream)==EmbeddedHash()
            && !SharedWrite(File.GetAccessControl(file)) && !SharedWrite(Directory.GetAccessControl(backup))
            && !SharedWrite(Directory.GetAccessControl(home));
    }
    static XElement SingleChild(XElement e,string name){
        if(e==null||e.Elements().Count()!=1)return null;
        return e.Element(Ns+name);
    }
    static string Value(XElement e,string name){return e==null?null:(string)e.Element(Ns+name);}
    static bool Match(XElement root,string sid,out string old,out Version stamp){
        old=null;stamp=null;
        if(root.Name!=Ns+"Task")return false;
        var info=root.Element(Ns+"RegistrationInfo");
        var principal=SingleChild(root.Element(Ns+"Principals"),"Principal");
        var trigger=SingleChild(root.Element(Ns+"Triggers"),"EventTrigger");
        var actions=root.Element(Ns+"Actions");
        var exec=SingleChild(actions,"Exec");
        var settings=root.Element(Ns+"Settings");
        if(info==null||principal==null||trigger==null||exec==null||settings==null)return false;
        if(Value(info,"URI")!=@"\"+Name||!Descriptions.Contains(Value(info,"Description"))||
            Value(principal,"UserId")!=sid||Value(principal,"LogonType")!="InteractiveToken"||
            (Value(principal,"RunLevel")??"LeastPrivilege")!="LeastPrivilege"||
            (string)principal.Attribute("id")!="CurrentUser"||(string)actions.Attribute("Context")!="CurrentUser"||
            principal.Element(Ns+"GroupId")!=null||principal.Element(Ns+"RequiredPrivileges")!=null||
            (Value(settings,"Hidden")??"false")!="false"||(Value(settings,"Enabled")??"true")!="true"||
            (Value(trigger,"Enabled")??"true")!="true"||Value(trigger,"Subscription")!=Subscription||
            trigger.Element(Ns+"ValueQueries")!=null||trigger.Element(Ns+"Repetition")!=null||
            !Equal(Value(exec,"Command"),PowerShell)||exec.Elements().Count()!=2)return false;
        string args=Value(exec,"Arguments");
        if(args==null||!args.StartsWith(Args,StringComparison.Ordinal)||args.Length<=Args.Length+1||
            !args.EndsWith("\"",StringComparison.Ordinal))return false;
        string file=args.Substring(Args.Length,args.Length-Args.Length-1);
        if(!PlainPath(file))return false;
        string dir=Path.GetFileName(Path.GetDirectoryName(file));
        if(!Equal(dir,"backup")&&dir!="自动备份")return false;
        string marker=Value(info,"Version");
        if(marker!=null&&!Version.TryParse(marker,out stamp))return false;
        old=file;
        return true;
    }

    static bool SameDefinition(string a,string b){
        return a==b||XNode.DeepEquals(XElement.Parse(a),XElement.Parse(b));
    }
    static bool Equivalent(string actual,XElement expected){
        // Task Scheduler may reorder RegistrationInfo fields on serialization.
        var a=XElement.Parse(actual);
        var b=new XElement(expected);
        if(Value(a.Element(Ns+"RegistrationInfo"),"Version")!=Value(b.Element(Ns+"RegistrationInfo"),"Version"))return false;
        a.Elements(Ns+"RegistrationInfo").Elements(Ns+"Version").Remove();
        b.Elements(Ns+"RegistrationInfo").Elements(Ns+"Version").Remove();
        return XNode.DeepEquals(a,b);
    }
    static void Archive(string folder,string xml,Version version){
        Directory.CreateDirectory(folder);
        string path=Path.Combine(folder,"before-"+version+"-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N")+".xml");
        using(var f=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        using(var writer=new StreamWriter(f,Encoding.Unicode)){writer.Write(xml);writer.Flush();f.Flush(true);}
        if(File.ReadAllText(path)!=xml)throw new IOException("Task archive readback failed.");
    }

    internal static TaskReport Evaluate(IBackupSchedule schedule,string sid,string target,Version here,
        string archive,bool migrate,bool elevated){
        var task=schedule.Read();
        if(task==null)return new TaskReport(TaskHealth.Missing);
        if(task.State==1)return new TaskReport(TaskHealth.Disabled);
        if(task.State==2||task.State==4)return new TaskReport(TaskHealth.Busy);
        if(task.State!=3)return new TaskReport(TaskHealth.Unavailable);
        string old;Version stamp;
        XElement plan;
        try{
            plan=XElement.Parse(task.Xml);
            if(!Match(plan,sid,out old,out stamp))return new TaskReport(TaskHealth.Unrecognized);
        }catch(Exception){return new TaskReport(TaskHealth.Unrecognized);}
        if(stamp!=null&&stamp>here)return new TaskReport(TaskHealth.Newer,old);
        try{
            if(!IsFixedUnlinked(target))return new TaskReport(TaskHealth.UnsafePackage,old);
            using(var file=File.Open(target,FileMode.Open,FileAccess.Read,FileShare.Read)){
                if(!TrustedDestination(target,file))return new TaskReport(TaskHealth.UnsafePackage,old);
                if(Equal(old,target))return new TaskReport(TaskHealth.Current,target);
                return CompareAndMove(schedule,task,plan,stamp,here,old,target,archive,migrate,elevated);
            }
        }catch(Exception){return new TaskReport(TaskHealth.UnsafePackage,old);}
    }

    static TaskReport CompareAndMove(IBackupSchedule schedule,TaskSnapshot task,XElement plan,Version stamp,
        Version here,string old,string target,string archive,bool migrate,bool elevated){
        // Prior to 2.2 the task had no version. Check the adjacent application
        // too, since replacing files in place need not rewrite a task.
        if(File.Exists(old)){
            if(!IsFixedUnlinked(old))return new TaskReport(TaskHealth.Unrecognized);
            string exe=Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(old)),"AnyConnectGuardian.exe");
            if(File.Exists(exe)){
                Version installed;
                if(!Version.TryParse(Config.VersionOf(exe),out installed))return new TaskReport(TaskHealth.Unrecognized);
                if(stamp==null||installed>stamp)stamp=installed;
            }
            if(stamp!=null&&stamp>here)return new TaskReport(TaskHealth.Newer,old);
            if(stamp!=null&&stamp==here)return new TaskReport(TaskHealth.SameVersion,old);
            if(new FileInfo(old).Length>524288)return new TaskReport(TaskHealth.Unrecognized);
            string hash=Config.HashFile(old);
            if(hash!=LegacyHash&&hash!=V21Hash&&hash!=EmbeddedHash())return new TaskReport(TaskHealth.Unrecognized);
        }
        if(!migrate)return new TaskReport(TaskHealth.Pending,old);
        if(elevated)return new TaskReport(TaskHealth.Elevated,old);
        plan.Element(Ns+"RegistrationInfo").SetElementValue(Ns+"Version",here.ToString());
        plan.Element(Ns+"Actions").Element(Ns+"Exec").SetElementValue(Ns+"Arguments",Args+target+"\"");
        string submitted=null;
        try{
            Archive(archive,task.Xml,here);
            var live=schedule.Read();
            if(live==null||live.State!=3||!SameDefinition(task.Xml,live.Xml))return new TaskReport(TaskHealth.Changed);
            submitted=schedule.Update(plan.ToString(SaveOptions.DisableFormatting));
            var after=schedule.Read();
            if(after!=null&&after.State!=1&&Equivalent(after.Xml,plan))
                return new TaskReport(TaskHealth.Migrated,target);
        }catch(Exception){ /* Verify the actual outcome even if COM returned an error. */ }
        try{
            var now=schedule.Read();
            if(now==null||now.State!=3)return new TaskReport(TaskHealth.Changed);
            if(Equivalent(now.Xml,plan))return new TaskReport(TaskHealth.Migrated,target);
            if(SameDefinition(now.Xml,task.Xml))return new TaskReport(TaskHealth.Failed,old);
            // Never undo a concurrent edit. Only roll back our own returned registration.
            if(submitted==null||!SameDefinition(submitted,now.Xml))return new TaskReport(TaskHealth.Changed);
            schedule.Update(task.Xml);
            var restored=schedule.Read();
            if(restored!=null&&SameDefinition(restored.Xml,task.Xml))return new TaskReport(TaskHealth.Restored,old);
        }catch(Exception){}
        return new TaskReport(TaskHealth.Failed);
    }
}
}
