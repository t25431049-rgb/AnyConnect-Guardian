using System;
using System.Drawing;
using System.Windows.Forms;
using System.Text;
using System.Linq;
using System.IO;
namespace AcRescue {
internal static class Preview {
    // All published images use synthetic data. No scan is performed here.
    static Diagnosis Demo(){
        var t=new DateTime(2026,5,14,9,37,12);
        var live=new Live{Machine="sample",Binary="sample",Version="5.1.10.233",UI="5.1.10.813",
            Running=true,ServicePresent=true,ScmStart="D:2",DriverOk=true,AdapterKnown=true,AdapterExists=true,Address=true,
            AgentStatus=Lang.T("正在运行","Running"),DriverStatus=Lang.T("vpnva 运行中   acsock 运行中","vpnva running   acsock running")};
        live.Fields=Config.Fields(live.UI);
        live.Values=live.Fields.Select(f=>f.Expected??"-").ToArray();
        var d=new Diagnosis{State=live,Time=t,Connected=t.AddMinutes(-7),Scanned=86,Profile=Lang.T("VPN 配置 1 份，其他 XML 0 份，无法解析 0 份","VPN 1   /   Other XML 0   /   Unreadable 0"),Proxy=Lang.T("手动代理未启用，未配置自动脚本地址","Manual proxy off, no PAC URL")};
        var b=Snapshot.From(live,false,Config.All);
        b.Created=t.AddMinutes(-6).ToUniversalTime();d.Backups.Add(b);
        return d;
    }
    internal static void Capture(Form form,string path){
        form.Opacity=0;form.ShowInTaskbar=false;form.Show();Application.DoEvents();
        using(var bmp=new Bitmap(form.ClientSize.Width,form.ClientSize.Height)){
            using(var all=new Bitmap(form.Width,form.Height)){
                form.DrawToBitmap(all,new Rectangle(0,0,all.Width,all.Height));
                using(var g=Graphics.FromImage(bmp)){
                    int border=(form.Width-form.ClientSize.Width)/2;
                    g.DrawImageUnscaled(all,-border,-(form.Height-form.ClientSize.Height-border));
                }
            }
            bmp.Save(path+".png",System.Drawing.Imaging.ImageFormat.Png);
        }
    }
    [STAThread] static int Main(string[] args){
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        Console.OutputEncoding=Encoding.UTF8;
        for(int m=0;m<16;m++)Config.Need(Dashboard.Want((m&1)!=0,(m&2)!=0,(m&4)!=0,(m&8)!=0)==(m==3||m==5||m==7),"power matrix");
        foreach(bool en in new[]{false,true}){
            Lang.English=en;var d=Demo();
            Config.Need(App.Name==(en?"AnyConnect Guardian":"AnyConnect 守护者"),"localized product title");
            Config.Need(d.Report(new Plan(d.State,d.Backups[0])).StartsWith(App.Name),"localized report header");
            using(var ui=new Dashboard(false)){
                ui.Populate(d);ui.SelectTab(0);
                Config.Need(ui.quick.Enabled&&ui.smart.Enabled&&ui.deep.Enabled,"repair controls");
                Config.Need(ui.quick.Text==Recovery.Title(RepairMode.Quick),"one-click title");
                Capture(ui,en?"docs/en":"docs/zh");
                var check=new DeepScan{State=d.State,Acl=true,Device=DeviceCondition.Ready,
                    Evidence=new InstallEvidence{Registered=true,Package=true,Proven=31,Identity="sample",AgentSigned=true,UiSigned=true,Restricted=true}};
                d.State.ScmStart="D:2";
                using(var tools=new RepairDialog(check)){
                    Config.Need(!tools.start.Enabled&&check.Rows().Length==7,"deep repair gates");
                    if(en)Config.Need(!System.Text.RegularExpressions.Regex.IsMatch(check.Report(),@"[\u4e00-\u9fff]"),"mixed deep report");
                    Capture(tools,en?"docs/deep-en":"docs/deep-zh");
                    tools.smart.PerformClick();Config.Need(tools.Next==NextAction.Smart,"deep repair action");
                }
                for(int i=1;i<=Dashboard.OptionsPage;i++){ui.SelectTab(i);Application.DoEvents();}
                Config.Need(ui.closeChoice.SelectedIndex==0&&!ui.launchOnLogin.Checked&&!ui.loginInTray.Enabled&&ui.minimizeToTray.Checked,"window defaults");
                Capture(ui,en?"docs/settings-en":"docs/settings-zh");
                using(var prompt=new CloseChoiceDialog()){
                    Config.Need(!prompt.remember.Checked,"remember is opt-in");
                    Capture(prompt,en?"docs/close-en":"docs/close-zh");
                }
                if(en)Config.Need(!System.Text.RegularExpressions.Regex.IsMatch(d.Report(new Plan(d.State,d.Backups[0])),@"[\u4e00-\u9fff]"),"mixed report");
                d.State.Address=false;d.State.Offline=true;d.State.Values[0]="D:0";
                var p=new Plan(d.State,d.Backups[0]);
                using(var picker=new Picker(p)){
                    Capture(picker,en?"build/preview-en":"build/preview-zh");
                    Config.Need(picker.Mask==1,"picker");
                }
            }
        }
        try{WindowTests.Run();}
        catch(Exception error){
            for(var e=error;e!=null;e=e.InnerException)Console.Error.WriteLine(e.GetType().Name+" "+e.Message);
            return 1;
        }
        string previous=Vault.Folder;
        string temp=Path.Combine(Path.GetTempPath(),"AnyConnectGuardian-ui-"+Guid.NewGuid().ToString("N"));
        Vault.Folder=Path.Combine(temp,"Vault");
        try{
            for(int i=0;i<2;i++){
                bool before=Lang.English;App.RestartLanguage=false;
                using(var form=new Dashboard(false)){
                    form.Populate(Demo());form.Opacity=0;form.ShowInTaskbar=false;
                    form.Shown+=(o,e)=>form.BeginInvoke((Action)(()=>form.language.PerformClick()));
                    Application.Run(form);
                }
                Config.Need(App.RestartLanguage && Lang.English!=before && Lang.Load()==Lang.English,"language switch");
            }
            Console.WriteLine("PASS • Bilingual switch, preference file and second message loop.");
        }finally{
            Vault.Folder=previous;
            File.Delete(Path.Combine(temp,"language.txt"));
            if(Directory.Exists(temp))Directory.Delete(temp,false);
        }
        if(args.Contains("--local")){
            var deep=DeepScan.Run();
            Console.WriteLine(deep.Report());
            var d=Diagnosis.Scan();Console.WriteLine("task: "+Dashboard.TaskState());
            Console.WriteLine("compatible backup: "+d.Backups.Any(b=>!b.Undo&&b.Compatible(d.State)));
            Console.WriteLine("readable: "+(d.State.Block=="")+" / "+d.State.AdapterText);
            Console.WriteLine("report contains Han characters: "+System.Text.RegularExpressions.Regex.IsMatch(d.Report(new Plan(d.State,d.Backups.FirstOrDefault())),@"[\u4e00-\u9fff]"));
        }
        Console.WriteLine("PASS • 16 power states, two dashboards, five tabs, close dialogs and restore previews.");
        return 0;
    }
}
}
