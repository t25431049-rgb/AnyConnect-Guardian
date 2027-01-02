using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace AcRescue {
// Uses only disposable test paths. The actual Startup folder and preferences are never written.
internal static class WindowTests {
    static int count;
    static void Check(bool condition,string label){
        if(!condition)throw new Exception("Window behavior: "+label);
        count++;
        if(Environment.GetEnvironmentVariable("GUARDIAN_TRACE_TESTS")=="1")Console.WriteLine("OK "+count+" "+label);
    }
    static void Click(CheckBox control){
        typeof(CheckBox).GetMethod("OnClick",BindingFlags.Instance|BindingFlags.NonPublic)
            .Invoke(control,new object[]{EventArgs.Empty});
    }
    static void Choose(ComboBox control,CloseAction action){
        control.SelectedIndex=(int)action;
        typeof(ComboBox).GetMethod("OnSelectionChangeCommitted",BindingFlags.Instance|BindingFlags.NonPublic)
            .Invoke(control,new object[]{EventArgs.Empty});
    }
    static void ExpectDialog(Dashboard ui,bool remember,CloseAction action,Action shown){
        ui.CreateClosePrompt=delegate{
            var prompt=new CloseChoiceDialog{Opacity=0};
            prompt.Shown+=(o,e)=>prompt.BeginInvoke((Action)delegate{
                shown();
                prompt.remember.Checked=remember;
                if(action==CloseAction.Tray)prompt.keep.PerformClick();
                else if(action==CloseAction.Exit)prompt.exit.PerformClick();
                else prompt.Close();
            });
            return prompt;
        };
    }
    static Dashboard FormFor(WindowOptions options){
        var ui=new Dashboard(false,false,options){ShowInTaskbar=false,Opacity=0};
        ui.Show();ui.SelectTab(Dashboard.OptionsPage);Application.DoEvents();
        return ui;
    }
    static void CheckStartup(StartupShortcut shortcut,WindowOptions options,string ini){
        Check(shortcut.Read()==StartupState.Off,"no startup by default");
        using(var ui=FormFor(options)){
            Check(!ui.launchOnLogin.Checked&&!ui.loginInTray.Enabled,"inactive dependency");
            Click(ui.launchOnLogin);
            Check(shortcut.Read()==StartupState.Current&&ui.loginInTray.Enabled,"create verified shortcut");
            Check(ui.loginInTray.Checked&&ui.minimizeToTray.Checked,"tray defaults");
            var other=new StartupShortcut(Path.GetDirectoryName(shortcut.PathName),Path.Combine(Path.GetDirectoryName(ini),"AnyConnectGuardian.exe"));
            Check(other.Read()==StartupState.OtherCopy,"distinguish another directory");
            Click(ui.loginInTray);Click(ui.minimizeToTray);
            var stored=new WindowOptions(ini,shortcut);
            Check(!stored.StartInTray&&!stored.MinimizeToTray&&stored.OnClose==CloseAction.Ask,"save independent preferences");
            ui.WindowState=FormWindowState.Minimized;Application.DoEvents();
            Check(ui.Visible&&ui.WindowState==FormWindowState.Minimized,"taskbar minimize");
            ui.ShowDashboard(null,EventArgs.Empty);
            Click(ui.minimizeToTray);
            ui.WindowState=FormWindowState.Minimized;Application.DoEvents();
            Check(!ui.Visible,"minimize to tray");
            ui.ShowDashboard(null,EventArgs.Empty);
            Check(ui.Visible&&ui.WindowState==FormWindowState.Normal,"restore from tray");
            ui.hideNow.PerformClick();
            Check(!ui.Visible,"immediate hide");
            ui.ShowDashboard(null,EventArgs.Empty);
            Click(ui.launchOnLogin);
            Check(!File.Exists(shortcut.PathName)&&!ui.loginInTray.Enabled,"remove only the managed link");
            Check(new WindowOptions(ini,shortcut).MinimizeToTray,"removal leaves window settings intact");
            ui.QuitGuardian();
        }
        File.WriteAllText(shortcut.PathName,"not a managed shortcut");
        bool rejected=false;
        try{shortcut.Change(true,StartupState.Off);}catch(IOException){rejected=true;}
        Check(rejected&&File.ReadAllText(shortcut.PathName)=="not a managed shortcut","do not overwrite another file");
        rejected=false;
        try{shortcut.Change(false,StartupState.Current);}catch(IOException){rejected=true;}
        Check(rejected&&File.Exists(shortcut.PathName),"do not remove another file");
        File.Delete(shortcut.PathName);
    }
    static void CheckClose(string ini,bool en){
        Lang.English=en;int shown=0;
        var options=new WindowOptions(ini,null);
        options.Save(true,true,CloseAction.Ask);
        using(var ui=FormFor(options)){
            Check(ui.UseCloseChoice(CloseReason.UserClosing),"normal X");
            Check(!ui.UseCloseChoice(CloseReason.WindowsShutDown)&&!ui.UseCloseChoice(CloseReason.ApplicationExitCall)
                &&!ui.UseCloseChoice(CloseReason.TaskManagerClosing),"system exit bypass");
            Check(ui.closeChoice.Text==(en?"Ask every time":"每次询问"),"localized Ask");
            ExpectDialog(ui,true,CloseAction.Ask,()=>shown++);
            ui.Close();Application.DoEvents();
            Check(shown==1&&ui.Visible&&new WindowOptions(ini,null).OnClose==CloseAction.Ask,"dismiss X does not save");
            ExpectDialog(ui,false,CloseAction.Tray,()=>shown++);
            ui.Close();Application.DoEvents();
            Check(shown==2&&!ui.Visible&&!ui.IsDisposed&&options.OnClose==CloseAction.Ask,"keep in tray once");
            ui.ShowDashboard(null,EventArgs.Empty);
            ExpectDialog(ui,true,CloseAction.Tray,()=>shown++);
            ui.Close();Application.DoEvents();
            Check(shown==3&&!ui.Visible&&ui.closeChoice.SelectedIndex==1,"ask again and remember tray");
            ui.QuitGuardian();
            Check(shown==3&&ui.IsDisposed,"explicit quit from hidden tray");
        }
        using(var ui=FormFor(new WindowOptions(ini,null))){
            ExpectDialog(ui,false,CloseAction.Ask,()=>shown++);
            ui.Close();
            Check(shown==3&&!ui.Visible&&!ui.IsDisposed,"silent tray after restart");
            ui.ShowDashboard(null,EventArgs.Empty);
            Choose(ui.closeChoice,CloseAction.Ask);
            Check(new WindowOptions(ini,null).OnClose==CloseAction.Ask,"reset to ask");
            ExpectDialog(ui,false,CloseAction.Exit,()=>shown++);
            ui.Close();
            Check(shown==4&&ui.IsDisposed&&new WindowOptions(ini,null).OnClose==CloseAction.Ask,"one-time exit");
        }
        using(var ui=FormFor(new WindowOptions(ini,null))){
            ExpectDialog(ui,true,CloseAction.Exit,()=>shown++);
            ui.Close();
            Check(shown==5&&ui.IsDisposed&&new WindowOptions(ini,null).OnClose==CloseAction.Exit,"remember exit");
        }
        using(var ui=FormFor(new WindowOptions(ini,null))){
            ExpectDialog(ui,false,CloseAction.Ask,()=>shown++);
            ui.Close();
            Check(shown==5&&ui.IsDisposed,"silent exit after restart");
        }
        using(var ui=FormFor(new WindowOptions(ini,null))){
            Choose(ui.closeChoice,CloseAction.Ask);
            ExpectDialog(ui,false,CloseAction.Ask,()=>shown++);
            App.RestartLanguage=true;
            try{ui.Close();Check(shown==5&&ui.IsDisposed,"language restart bypass");}
            finally{App.RestartLanguage=false;}
        }
        using(var ui=FormFor(new WindowOptions(ini,null))){
            ExpectDialog(ui,false,CloseAction.Ask,()=>shown++);
            ui.QuitGuardian();
            Check(shown==5&&ui.IsDisposed,"explicit tray quit bypasses Ask");
        }
    }
    static void CheckLaunch(bool fromLogin,bool startHidden){
        using(var wake=new EventWaitHandle(false,EventResetMode.AutoReset))
        using(var timer=new System.Windows.Forms.Timer{Interval=50})
        using(var ui=new Dashboard(false,fromLogin,new WindowOptions(null,null){StartInTray=startHidden},wake){Opacity=0,ShowInTaskbar=false}){
            int ticks=0,shown=0;bool opened=false;
            ui.Shown+=(o,e)=>shown++;
            timer.Tick+=delegate{
                if(++ticks==1){
                    bool hidden=fromLogin&&startHidden;
                    Check(ui.IsHandleCreated&&ui.Visible!=hidden&&shown==(hidden?0:1),"first visibility and no flash");
                    wake.Set();
                }else if(ui.Visible||ticks>80){
                    opened=ui.Visible&&ui.WindowState==FormWindowState.Normal;
                    timer.Stop();ui.QuitGuardian();
                }
            };
            timer.Start();
            Application.Run(ui);
            Check(opened,"subsequent manual activation");
        }
    }
    internal static void Run(){
        string dir=Path.Combine(Path.GetDirectoryName(typeof(WindowTests).Assembly.Location),"window-test-"+Guid.NewGuid().ToString("N"));
        string ini=Path.Combine(dir,"window.ini");
        var shortcut=new StartupShortcut(Path.Combine(dir,"模拟 Startup"),Path.GetFullPath(@"build\AnyConnectGuardian.exe"));
        Directory.CreateDirectory(dir);
        try{
            var options=new WindowOptions(ini,shortcut);
            Check(options.OnClose==CloseAction.Ask&&options.MinimizeToTray&&options.StartInTray,"fresh user");
            Check(!File.Exists(ini),"no file until an explicit change");
            CheckStartup(shortcut,options,ini);
            CheckClose(ini,false);CheckClose(ini,true);
            foreach(bool fromLogin in new[]{false,true})
                foreach(bool hidden in new[]{false,true})CheckLaunch(fromLogin,hidden);
            File.WriteAllText(ini,"OnClose=unexpected\r\nMinimizeToTray=invalid");
            var fallback=new WindowOptions(ini,null);
            Check(fallback.OnClose==CloseAction.Ask&&fallback.MinimizeToTray,"invalid entries fall back to defaults");
            Console.WriteLine("PASS • "+count+" startup, tray, activation and close-dialog checks.");
        }finally{
            File.Delete(ini);if(File.Exists(shortcut.PathName))File.Delete(shortcut.PathName);
            if(Directory.Exists(Path.GetDirectoryName(shortcut.PathName)))Directory.Delete(Path.GetDirectoryName(shortcut.PathName),false);
            Directory.Delete(dir,false);
        }
    }
}
}
