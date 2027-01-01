#if TEST
using System;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Win32;
namespace AcRescue{
partial class Tests{
    static int count;
    static void Good(bool ok,string text){Config.Need(ok,text);Console.WriteLine("PASS  "+text);count++;}
    static bool Fails(Action test){try{test();return false;}catch{return true;}}
    static Live Read(){
        var s=new Live{Machine="mock",Binary="mock",UI="5.1.10.813",Version="5.1.10.233",ServicePresent=true,Running=true,DriverOk=true,AdapterKnown=true,AdapterExists=true,Offline=true};
        s.Fields=Config.Fields(s.UI);
        s.Values=s.Fields.Select(f=>SystemStore.Read(f)).ToArray();
        s.ScmStart=s.Values[Config.Start];return s;
    }
    static void Seed(){
        foreach(var f in Config.Fields("5.1.10.813")){
            if(f.Expected==null)continue;
            using(var key=Registry.CurrentUser.CreateSubKey(SystemStore.TestRoot+@"\"+f.Key)){
                string v=f.Expected.Substring(2);
                switch(f.Expected[0]){
                    case 'D':key.SetValue(f.Name,Int32.Parse(v));break;
                    case 'E':key.SetValue(f.Name,v,RegistryValueKind.ExpandString);break;
                    case 'M':key.SetValue(f.Name,new[]{v},RegistryValueKind.MultiString);break;
                    default:key.SetValue(f.Name,v);break;
                }
            }
        }
    }
    static int Main(){
        Console.OutputEncoding=Encoding.UTF8;
        string root=SystemStore.TestRoot;
        Vault.Folder=Path.Combine(Environment.CurrentDirectory,"test-"+Guid.NewGuid().ToString("N"));
        using(var k=Registry.CurrentUser.OpenSubKey(root))if(k!=null)return 5;
        try{
            Seed();var s=Read();
            Good(s.BackupBlock=="","模拟注册表基线和四种注册表类型");
            var b=Vault.Save(s,false,Config.All);
            b=Vault.Load(b.ID);
            Good(b.Values.SequenceEqual(s.Values),"DPAPI 加密、落盘和回读");
            Good(new Plan(s,b).Diff==0,"一致时零写入");
            Good(Fails(()=>Vault.Load("..\\x")),"拒绝非 GUID 文件名");
            var file=Vault.FileFor(b.ID);
            var data=File.ReadAllBytes(file);data[data.Length-5]^=1;File.WriteAllBytes(file,data);
            Good(Fails(()=>Vault.Load(b.ID)),"拒绝被篡改的快照");
            b=Vault.Save(s,false,Config.All);
            var forged=Snapshot.From(s,false,Config.All);forged.Values[3]="S:other.exe";
            Good(Fails(()=>Snapshot.Decode(forged.Encode())),"拒绝未知界面启动路径");
            SystemStore.Write(0,s.Fields[0],"D:0"); SystemStore.Write(1,s.Fields[1],"S:off");
            SystemStore.Write(2,s.Fields[2],"-"); SystemStore.Write(5,s.Fields[5],"D:4");
            using(var k=Registry.CurrentUser.OpenSubKey(root+@"\"+Config.Product,true)){
                k.DeleteSubKeyTree("UI");k.SetValue("Unrelated","unchanged");
            }
            var bad=Read();
            Good(Fails(()=>Vault.Save(bad,false,Config.All)),"异常状态不能覆盖备份");
            var p=new Plan(bad,b);
            Good(p.Eligible==63&&p.Diff==63&&p.Gate=="","识别全 6 项差异及缺失的 UI 子键");
            bad.Offline=false; Good(Fails(()=>p.Apply(63,p.Fingerprint(63))),"网卡在线阻止写入");
            bad.Offline=true;bad.AdapterKnown=false;Good(p.Gate!="","未知网卡状态阻止写入");bad.AdapterKnown=true;
            bad.Machine="other";Good(p.Gate!="","账户或机器变化阻止写入");bad.Machine="mock";
            bad.Binary="other";Good(p.Gate!="","关键文件变化阻止写入");bad.Binary="mock";
            bad.UI="5.1.0";Good(p.Gate!="","版本变化阻止写入");bad.UI=b.UI;
            bad.Values[6]="E:wrong";Good(p.Gate!="","服务路径变化阻止写入");bad.Values[6]=s.Values[6];
            Good(Fails(()=>p.Apply(64,p.Fingerprint(64))),"越界写入被拒绝");
            Good(Fails(()=>p.Apply(1,"stale")),"预览不一致被拒绝");
            SystemStore.FailAt=4;
            Good(Fails(()=>p.Apply(63,p.Fingerprint(63)))&&Read().Values.Select((v,i)=>Config.Same(v,bad.Values[i])).All(x=>x),"模拟中途写失败并回退 4 项");
            p=new Plan(Read(),b);
            var undo=p.Apply(1,p.Fingerprint(1));
            Good(new Plan(Read(),b).Diff==62&&undo.Undo&&undo.Mask==1,"仅修复选定项目并记下操作范围");
            var u=new Plan(Read(),Vault.Load(undo.ID));u.Apply(1,u.Fingerprint(1));
            Good(new Plan(Read(),b).Diff==63,"回到操作前状态");
            p=new Plan(Read(),b);
            undo=p.Apply(63,p.Fingerprint(63));
            Good(Read().Values.SequenceEqual(b.Values),"六项回读一致，服务启动使用模拟存储");
            using(var k=Registry.CurrentUser.OpenSubKey(root+@"\"+Config.Product))
                Good((string)k.GetValue("Unrelated")=="unchanged","保留无关值");
            u=new Plan(Read(),Vault.Load(undo.ID));u.Apply(63,u.Fingerprint(63));
            Good(Config.Missing(Read().Values[2])&&Config.Missing(Read().Values[3]),"撤回原先缺失的值");
            p=new Plan(Read(),b);
            SystemStore.Write(1,s.Fields[1],"S:changed");
            Good(Fails(()=>p.Apply(3,p.Fingerprint(3)))&&Read().Values[1]=="S:changed"&&Read().Values[0]=="D:0","拒绝覆盖并发修改，回退其他写入");
            SystemStore.Write(3,s.Fields[3],"S:unknown");
            p=new Plan(Read(),b);undo=p.Apply(8,p.Fingerprint(8));
            Good(new Plan(Read(),undo).Eligible==0,"不允许撤销到未知启动路径");
            RepairTests();
            Console.WriteLine("通过 "+count+" 项。");return 0;
        }catch(Exception ex){Console.WriteLine(ex.ToString());return 1;}
        finally{
            if(root==SystemStore.TestRoot&&root.StartsWith(@"Software\AcRescue-Test-")&&root.Length==55)
                Registry.CurrentUser.DeleteSubKeyTree(root,false);
            if(Directory.Exists(Vault.Folder)){
                foreach(string path in Directory.GetFiles(Vault.Folder,"*.acv"))File.Delete(path);
                Directory.Delete(Vault.Folder,false);
            }
        }
    }
}
}
#endif
