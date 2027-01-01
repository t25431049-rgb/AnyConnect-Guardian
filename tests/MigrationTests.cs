using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace AcRescue {
// Synthetic tasks only. No Task Scheduler calls, real VPN connections or vault access.
internal static class MigrationTests {
    static readonly XNamespace Ns="http://schemas.microsoft.com/windows/2004/02/mit/task";
    const string Sid="S-1-5-21-100-101-102-1003";
    static readonly string Base=Path.Combine(Path.GetDirectoryName(typeof(MigrationTests).Assembly.Location),"migration-"+Guid.NewGuid().ToString("N"));
    static readonly string OriginalPath=Path.Combine(Base,@"旧版 & VPN\backup\EventBackup.ps1");
    static readonly string Target=Path.Combine(Base,@"新版 & Guardian\backup\EventBackup.ps1");
    static readonly string Archive=Path.Combine(Base,"private");
    static int count;
    sealed class Fake : IBackupSchedule {
        internal string Xml;
        internal int State=3,Writes,Reads;
        internal bool Deny,ReadbackMismatch,Concurrent,ExternalLater,LostResponse,Reordered;
        internal Fake(string xml){Xml=xml;}
        public TaskSnapshot Read(){
            Reads++;
            if(Concurrent&&Reads==2)Xml=Xml.Replace("PT2M","PT3M");
            if(ExternalLater&&Reads==3)Xml=Xml.Replace("PT2M","PT4M");
            return Xml==null?null:new TaskSnapshot(Xml,State);
        }
        public string Update(string proposed){
            if(Deny)throw new UnauthorizedAccessException();
            Writes++;
            Xml=proposed;
            if(Writes==1&&ReadbackMismatch)Xml=Xml.Replace("PT2M","PT3M");
            if(Reordered){
                var doc=XElement.Parse(Xml);
                var info=doc.Element(Ns+"RegistrationInfo");
                var version=info.Element(Ns+"Version");
                version.Remove();info.AddFirst(version);
                Xml=doc.ToString();
            }
            if(LostResponse)throw new IOException("No response");
            return Xml;
        }
    }
    static void Assert(bool ok,string name){
        if(!ok)throw new InvalidOperationException("Migration test failed: "+name);
        count++;
    }
    static string Fixture(string path,Version stamp=null){
        string setup=File.ReadAllText(@"backup\RegisterEvent.ps1");
        int start=setup.IndexOf("<Task version=",StringComparison.Ordinal);
        string sample=setup.Substring(start,setup.IndexOf("</Task>",start,StringComparison.Ordinal)-start+7);
        var root=XElement.Parse(sample.Replace("$account",Sid));
        var info=root.Element(Ns+"RegistrationInfo");
        info.Add(new XElement(Ns+"URI",@"\"+BackupTask.Name));
        info.SetElementValue(Ns+"Version",stamp==null?null:stamp.ToString());
        var exec=root.Element(Ns+"Actions").Element(Ns+"Exec");
        exec.SetElementValue(Ns+"Command",BackupTask.PowerShell);
        var args=exec.Element(Ns+"Arguments");
        args.Value=args.Value.Replace("$ps1",path);
        return root.ToString();
    }
    static TaskReport Run(Fake task,string dest=null,bool migrate=true,bool admin=false,string archive=null,Version version=null){
        return BackupTask.Evaluate(task,Sid,dest??Target,version??App.Version,archive??Archive,migrate,admin);
    }
    static void Skip(string xml,TaskHealth state,string reason,int taskState=3,string target=null,bool admin=false,bool move=true){
        var f=new Fake(xml){State=taskState};
        var result=Run(f,target,move,admin);
        Assert(result.Health==state&&f.Writes==0&&f.Xml==xml,reason+" ("+result.Health+")");
    }
    static void Check(){
        Directory.CreateDirectory(Path.GetDirectoryName(OriginalPath));
        Directory.CreateDirectory(Path.GetDirectoryName(Target));
        File.Copy(BackupTask.Script,OriginalPath);
        File.Copy(BackupTask.Script,Target);
        var xml=Fixture(OriginalPath);
        Assert(BackupTask.EmbeddedHash()==Config.HashFile(Target),"bundled backup matches the binary");
        Skip(null,TaskHealth.Missing,"no task / no automatic registration");
        Skip(xml,TaskHealth.Disabled,"disabled",1);
        Skip(xml,TaskHealth.Busy,"queued",2);
        Skip(xml,TaskHealth.Busy,"running",4);
        Skip(xml,TaskHealth.Unavailable,"unknown state",0);
        Skip(xml,TaskHealth.Elevated,"elevated process",admin:true);
        Skip(xml,TaskHealth.Pending,"read-only inspection",move:false);
        Skip(xml.Replace(Sid,"S-1-5-18"),TaskHealth.Unrecognized,"different identity");
        Skip(xml.Replace("LeastPrivilege","HighestAvailable"),TaskHealth.Unrecognized,"elevated task");
        Skip(xml.Replace("InteractiveToken","ServiceAccount"),TaskHealth.Unrecognized,"non-interactive identity");
        Skip(xml.Replace("EventID=2039","EventID=2010"),TaskHealth.Unrecognized,"different subscription");
        Skip(xml.Replace("</Triggers>","<LogonTrigger/></Triggers>"),TaskHealth.Unrecognized,"extra trigger");
        Skip(xml.Replace("</Actions>","<Exec/></Actions>"),TaskHealth.Unrecognized,"extra action");
        Skip(xml.Replace("powershell.exe","other.exe"),TaskHealth.Unrecognized,"another program");
        Skip(xml.Replace("-NoProfile","-Other"),TaskHealth.Unrecognized,"modified flags");
        Skip(xml.Replace("</Arguments>"," unexpected</Arguments>"),TaskHealth.Unrecognized,"extra arguments");
        Skip(xml.Replace("AnyConnect Guardian","Changed program"),TaskHealth.Unrecognized,"custom task description");
        Skip(xml.Replace("CurrentUser","Different"),TaskHealth.Unrecognized,"custom principal");
        Skip(xml.Replace("Hidden>false","Hidden>true"),TaskHealth.Unrecognized,"hidden task");
        Skip(xml.Replace(BackupTask.Name,"Different name"),TaskHealth.Unrecognized,"wrong task URI");
        Skip(xml.Replace("EventBackup.ps1","Other.ps1"),TaskHealth.Unrecognized,"wrong script name");
        Skip(Fixture(@"\\network\share\backup\EventBackup.ps1"),TaskHealth.Unrecognized,"network path");
        Skip(Fixture(@"C:\%TEMP%\backup\EventBackup.ps1"),TaskHealth.Unrecognized,"environment expansion");
        Skip(Fixture(@"C:\old\..\backup\EventBackup.ps1"),TaskHealth.Unrecognized,"path traversal");
        Skip("<no",TaskHealth.Unrecognized,"malformed definition");
        Skip(Fixture(Target),TaskHealth.Current,"in-place update");
        Skip(Fixture(OriginalPath,App.Version),TaskHealth.SameVersion,"do not switch between equivalent copies");
        var next=new Version(App.Version.Major,App.Version.Minor+1,0,0);
        Skip(Fixture(OriginalPath,next),TaskHealth.Newer,"prevent downgrade");
        Skip(Fixture(OriginalPath,next).Replace(next.ToString(),"bad"),TaskHealth.Unrecognized,"malformed version");
        Skip(xml,TaskHealth.UnsafePackage,"missing target",target:Path.Combine(Base,@"none\backup\EventBackup.ps1"));
        File.AppendAllText(Target,"# changed");
        Skip(xml,TaskHealth.UnsafePackage,"modified destination");
        File.Copy(BackupTask.Script,Target,true);
        File.AppendAllText(OriginalPath,"# changed");
        Skip(xml,TaskHealth.Unrecognized,"modified original");
        File.Copy(BackupTask.Script,OriginalPath,true);
        Assert(!Directory.Exists(Archive),"skips write no files");
        var fake=new Fake(xml){Reordered=true};
        var result=Run(fake);
        Assert(result.Health==TaskHealth.Migrated&&result.Script==Target&&fake.Writes==1,"migrate once with Chinese, spaces and &");
        Assert(File.ReadAllText(Directory.GetFiles(Archive).Single())==xml,"exact rollback definition saved");
        var migrated=XElement.Parse(fake.Xml);
        var previous=XElement.Parse(xml);
        Assert(migrated.Element(Ns+"RegistrationInfo").Element(Ns+"Version").Value==App.Version.ToString(),"version stamp");
        Assert(migrated.Descendants(Ns+"Arguments").Single().Value==("-NoProfile -NonInteractive -File \""+Target+"\""),"exact new argument");
        migrated.Descendants(Ns+"Arguments").Single().Value=previous.Descendants(Ns+"Arguments").Single().Value;
        migrated.Descendants(Ns+"Version").Single().Remove();
        Assert(XNode.DeepEquals(previous,migrated),"all other fields preserved");
        Assert(Run(fake).Health==TaskHealth.Current&&fake.Writes==1&&Directory.GetFiles(Archive).Length==1,"idempotent restart");
        Assert(Run(fake,OriginalPath,version:new Version(2,1,0,0)).Health==TaskHealth.Newer&&fake.Writes==1,"reopening older copy");
        Assert(Run(fake,OriginalPath,version:next).Health==TaskHealth.Migrated&&fake.Writes==2,"next Guardian release");
        var failing=new Fake(xml){ReadbackMismatch=true};
        Assert(Run(failing).Health==TaskHealth.Restored&&failing.Xml==xml&&failing.Writes==2,"verified rollback");
        var changed=new Fake(xml){Concurrent=true};
        Assert(Run(changed).Health==TaskHealth.Changed&&changed.Writes==0&&changed.Xml.Contains("PT3M"),"changed before commit");
        var later=new Fake(xml){ExternalLater=true};
        Assert(Run(later).Health==TaskHealth.Changed&&later.Writes==1&&later.Xml.Contains("PT4M"),"respect subsequent edits");
        var denied=new Fake(xml){Deny=true};
        Assert(Run(denied).Health==TaskHealth.Failed&&denied.Writes==0&&denied.Xml==xml,"access denied");
        var archiveError=new Fake(xml);
        Assert(Run(archiveError,archive:Target).Health==TaskHealth.Failed&&archiveError.Writes==0,"abort without task backup");
        var lost=new Fake(xml){LostResponse=true};
        Assert(Run(lost).Health==TaskHealth.Migrated&&lost.Writes==1,"recover after a lost COM response");
        var queued=new Fake(xml){State=4};
        Run(queued);queued.State=3;
        Assert(Run(queued).Health==TaskHealth.Migrated&&queued.Writes==1,"retry after active task");
        File.Delete(OriginalPath);
        var orphan=new Fake(xml);
        Assert(Run(orphan).Health==TaskHealth.Migrated&&orphan.Writes==1,"old folder removed before upgrade");
        Skip(Fixture(OriginalPath,next),TaskHealth.Newer,"protect newer task even if old files are missing");
        foreach(TaskHealth s in Enum.GetValues(typeof(TaskHealth))){
            Lang.English=false;string zh=new TaskReport(s).Summary;
            Lang.English=true;string en=new TaskReport(s).Summary;
            Assert(!String.IsNullOrEmpty(zh)&&zh!=en&&en.All(c=>c<0x4e00),"localized status "+s);
        }
    }
    static int Main(){
        Console.OutputEncoding=Encoding.UTF8;
        try{
            Check();Console.WriteLine("PASS • "+count+" migration checks using simulated tasks.");return 0;
        }catch(Exception e){Console.Error.WriteLine(e.ToString());return 1;}
        finally{
            foreach(string p in new[]{Target,OriginalPath}){
                if(File.Exists(p))File.Delete(p);
                var dir=Path.GetDirectoryName(p);
                if(Directory.Exists(dir))Directory.Delete(dir,false);
                if(Directory.Exists(Path.GetDirectoryName(dir)))Directory.Delete(Path.GetDirectoryName(dir),false);
            }
            if(Directory.Exists(Archive)){
                foreach(string p in Directory.GetFiles(Archive,"before-*.xml"))File.Delete(p);
                Directory.Delete(Archive,false);
            }
            if(Directory.Exists(Base))Directory.Delete(Base,false);
        }
    }
}
}
