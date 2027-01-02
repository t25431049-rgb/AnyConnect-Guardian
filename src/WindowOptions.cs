using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace AcRescue {
internal enum StartupState { Off, Current, OtherCopy, Conflict, Unavailable }

// A normal per-user Windows Startup shortcut. No Run keys or scheduled tasks.
// The shortcut itself is the source of truth. Never recreate a removed entry on launch.
internal sealed class StartupShortcut {
    internal const string Argument="--startup";
    internal const string FileName="AnyConnect Guardian.lnk";
    const string Description="AnyConnect Guardian (Windows sign-in)";
    readonly string folder,executable;
    internal StartupShortcut(string folder,string executable){
        this.folder=folder;
        this.executable=Path.GetFullPath(executable);
    }
    internal string PathName {get{return Path.Combine(folder,FileName);}}
    static void Release(object obj){if(obj!=null&&Marshal.IsComObject(obj))Marshal.FinalReleaseComObject(obj);}
    StartupState CheckLink(string path,bool create){
        object shell=null,link=null;
        try{
            shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
            link=((dynamic)shell).CreateShortcut(path);
            dynamic shortcut=link;
            if(create){
                shortcut.TargetPath=executable;
                shortcut.WorkingDirectory=Path.GetDirectoryName(executable);
                shortcut.Arguments=Argument;
                shortcut.Description=Description;
                shortcut.WindowStyle=1;
                shortcut.Save();
                return StartupState.Current;
            }
            string target=shortcut.TargetPath;
            if((string)shortcut.Arguments!=Argument||(string)shortcut.Description!=Description||
               !Path.IsPathRooted(target)||!String.Equals(Path.GetFileName(target),"AnyConnectGuardian.exe",StringComparison.OrdinalIgnoreCase))
                return StartupState.Conflict;
            return String.Equals(target,executable,StringComparison.OrdinalIgnoreCase)?StartupState.Current:StartupState.OtherCopy;
        }finally{Release(link);Release(shell);}
    }
    internal StartupState Read(){
        if(String.IsNullOrWhiteSpace(folder)||!Path.IsPathRooted(folder))return StartupState.Unavailable;
        try{
            if(!File.Exists(PathName))return Directory.Exists(PathName)?StartupState.Conflict:StartupState.Off;
            if((File.GetAttributes(PathName)&FileAttributes.ReparsePoint)!=0)return StartupState.Conflict;
            return CheckLink(PathName,false);
        }catch(Exception){return StartupState.Unavailable;}
    }
    internal void Change(bool enable,StartupState expected){
        var current=Read();
        if(current!=expected||current==StartupState.Conflict||current==StartupState.Unavailable)
            throw new IOException(Lang.T("启动项已改变或无法核实，请重新检查。","The startup shortcut changed or could not be verified. Check it again."));
        if(enable){
            if(current==StartupState.Current)return;
            if(current!=StartupState.Off||!File.Exists(executable))
                throw new IOException(Lang.T("请先停用旧目录的自启项。","Switch off the previous copy's shortcut first."));
            Directory.CreateDirectory(folder);
            // Verify before publishing. File.Copy with overwrite=false protects a concurrent change.
            var temp=Path.Combine(Path.GetTempPath(),"Guardian-"+Guid.NewGuid().ToString("N")+".lnk");
            try{
                CheckLink(temp,true);
                if(CheckLink(temp,false)!=StartupState.Current)throw new IOException(Lang.T("无法验证快捷方式。","Shortcut verification failed."));
                File.Copy(temp,PathName,false);
            }finally{File.Delete(temp);}
        }else if(current==StartupState.Current||current==StartupState.OtherCopy){
            File.Delete(PathName);
        }
        if(Read()!=(enable?StartupState.Current:StartupState.Off))
            throw new IOException(Lang.T("请核对 Windows 启动文件夹。","Check the Windows Startup folder."));
    }
}

internal enum CloseAction { Ask, Tray, Exit }
internal sealed class WindowOptions {
    internal static string Title {get{return Lang.T("启动与托盘","Startup & tray");}}
    internal readonly StartupShortcut Startup;
    readonly string path;
    internal bool StartInTray=true,MinimizeToTray=true;
    internal CloseAction OnClose=CloseAction.Ask;
    internal static WindowOptions Current(){
        var dir=Environment.GetFolderPath(Environment.SpecialFolder.Startup,Environment.SpecialFolderOption.DoNotVerify);
        return new WindowOptions(Path.Combine(Lang.Folder,"window.ini"),new StartupShortcut(dir,Application.ExecutablePath));
    }
    internal WindowOptions(string path,StartupShortcut shortcut){
        Startup=shortcut;
        this.path=path;
        if(path==null)return;
        try{
            if(!File.Exists(path)||new FileInfo(path).Length>4096)return;
            foreach(var line in File.ReadAllLines(path)){
                switch(line.Trim()){
                    case "StartInTray=0": StartInTray=false;break;
                    case "MinimizeToTray=0": MinimizeToTray=false;break;
                    case "OnClose=Tray": OnClose=CloseAction.Tray;break;
                    case "OnClose=Exit": OnClose=CloseAction.Exit;break;
                }
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    internal void Save(bool start,bool minimize,CloseAction close){
        if(path!=null){
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string text="StartInTray="+(start?"1":"0")+"\r\nMinimizeToTray="+(minimize?"1":"0")+
                "\r\nOnClose="+close+"\r\n";
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                File.WriteAllText(temp,text,Encoding.ASCII);
                if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
            }finally{File.Delete(temp);}
        }
        StartInTray=start;MinimizeToTray=minimize;OnClose=close;
    }
}

// A second manual launch should bring the running dashboard back from the tray.
// The event carries no commands or arguments, and is scoped to this Windows session.
internal static class WindowActivation {
    internal const string Name=@"Local\AnyConnectGuardian.ShowDashboard";
    internal static void Request(){
        try{using(var signal=EventWaitHandle.OpenExisting(Name))if(signal.Set())return;}
        catch(WaitHandleCannotBeOpenedException){}catch(UnauthorizedAccessException){}
        MessageBox.Show(Lang.T("程序已在运行。请双击托盘图标。","Already running. Double-click the tray icon."),App.Name);
    }
    internal static void Listen(Dashboard window,EventWaitHandle signal){
        RegisteredWaitHandle listener=null;
        Action start=delegate{
            if(listener!=null)return;
            listener=ThreadPool.RegisterWaitForSingleObject(signal,(state,timedOut)=>{
                try{window.BeginInvoke((Action)(()=>window.ShowDashboard(null,EventArgs.Empty)));}
                catch(InvalidOperationException){} // The window was closed while waking.
            },null,Timeout.Infinite,false);
        };
        if(window.IsHandleCreated)start();else window.HandleCreated+=(o,e)=>start();
        window.Disposed+=(o,e)=>{if(listener!=null)listener.Unregister(null);};
    }
}

internal sealed class CloseChoiceDialog:Surface {
    internal readonly CheckBox remember;
    internal readonly Button keep,exit;
    internal CloseChoiceDialog():base(App.Name,520,232){
        FormBorderStyle=FormBorderStyle.FixedDialog;StartPosition=FormStartPosition.CenterParent;
        MinimizeBox=false;ShowInTaskbar=false;BackColor=White;
        At(this,new PictureBox{Image=Icon.ToBitmap(),SizeMode=PictureBoxSizeMode.Zoom},22,21,41,41);
        Caption(this,Lang.T("保留在托盘，还是退出程序？","Keep Guardian running or exit?"),77,14,427,37,20,Ink,true);
        Caption(this,Lang.T("保留在托盘可继续防睡眠和接收断线提醒。\r\n退出会停止这两项功能，不影响自动备份任务。",
            "Stay-awake mode and disconnect alerts remain active in the tray. Exiting stops both. Automatic backups run separately."),78,55,421,66,14,Slate).TextAlign=ContentAlignment.TopLeft;
        keep=ActionButton(this,Lang.T("保留在托盘","Keep in tray"),24,125,230,44,Teal,White,(o,e)=>DialogResult=DialogResult.OK);
        exit=ActionButton(this,Lang.T("退出程序","Exit Guardian"),266,125,230,44,Paper,Ink,(o,e)=>DialogResult=DialogResult.No);
        remember=At(this,new CheckBox{Text=Lang.T("记住我的选择，下次不再提示","Remember my choice and don’t ask again"),
            Font=Face(13),ForeColor=Slate,Cursor=Cursors.Hand},25,180,470,35);
        AcceptButton=keep;ActiveControl=keep;
    }
    protected override bool ProcessDialogKey(Keys key){
        if(key==Keys.Escape){DialogResult=DialogResult.Cancel;return true;}
        return base.ProcessDialogKey(key);
    }
}

internal sealed partial class Dashboard {
    internal const int OptionsPage=4;
    readonly WindowOptions windowOptions;
    internal CheckBox launchOnLogin,loginInTray,minimizeToTray;
    internal ComboBox closeChoice;
    internal Button hideNow;
    internal Func<CloseChoiceDialog> CreateClosePrompt=()=>new CloseChoiceDialog();
    Label settingsFeedback;
    StartupState shortcutState;
    bool hideFirstShow,quitRequested,restoringWindow;
    Action initialScan;

    protected override void SetVisibleCore(bool visible){
        // Application.Run tries to show the main form. Create a message window for
        // scans and tray commands, without flashing the dashboard at sign-in.
        if(visible&&hideFirstShow){
            hideFirstShow=false;
            if(!IsHandleCreated)CreateHandle();
            base.SetVisibleCore(false);
            if(initialScan!=null){BeginInvoke(initialScan);initialScan=null;}
            return;
        }
        base.SetVisibleCore(visible);
    }
    internal void QuitGuardian(){quitRequested=true;Close();}
    internal bool UseCloseChoice(CloseReason reason){
        return reason==CloseReason.UserClosing&&!quitRequested&&!App.RestartLanguage;
    }
    void ClosingDashboard(object sender,FormClosingEventArgs e){
        if(e.Cancel||!UseCloseChoice(e.CloseReason))return;
        // A cancelled dialog never saves a preference or closes the dashboard.
        e.Cancel=true;
        var choice=windowOptions.OnClose;
        if(choice==CloseAction.Ask){
            using(var prompt=CreateClosePrompt()){
                var result=prompt.ShowDialog(this);
                if(result!=DialogResult.OK&&result!=DialogResult.No)return;
                choice=result==DialogResult.OK?CloseAction.Tray:CloseAction.Exit;
                if(prompt.remember.Checked){
                    SaveWindowOptions(windowOptions.StartInTray,windowOptions.MinimizeToTray,choice);
                }
            }
        }
        if(choice==CloseAction.Tray)Hide();
        else e.Cancel=false;
    }
    CheckBox Option(Panel page,string text,int x,int y,string detail){
        var item=At(page,new CheckBox{Text=text,Font=Face(15,true),ForeColor=Ink,
            AccessibleDescription=detail,Cursor=Cursors.Hand},x,y,418,30);
        Caption(page,detail,x+22,y+30,400,46,13,Slate).TextAlign=ContentAlignment.TopLeft;
        return item;
    }
    void SetupWindowOptions(Panel page,bool fromLogin,EventWaitHandle activate){
        hideFirstShow=fromLogin&&windowOptions.StartInTray;
        if(activate!=null)WindowActivation.Listen(this,activate);
        Caption(page,Lang.T("登录 Windows","Windows sign-in"),24,12,410,28,16,Teal,true);
        Caption(page,Lang.T("窗口行为","Window behavior"),498,12,422,28,16,Teal,true);
        Block(page,472,18,1,191,Paper);
        launchOnLogin=Option(page,Lang.T("开机自启","Start Guardian with Windows"),24,48,
            Lang.T("仅在当前用户登录后启动 Guardian，不会自动连接 VPN。","Starts Guardian for your Windows account only. It does not connect the VPN."));
        loginInTray=Option(page,Lang.T("自启时直接进入托盘","Start in the tray at sign-in"),24,133,
            Lang.T("自启时不弹出窗口。手动打开程序仍会显示主窗口。","Skip the dashboard at sign-in. Opening Guardian yourself still shows the window."));
        minimizeToTray=Option(page,Lang.T("最小化到托盘","Minimize to the tray"),498,48,
            Lang.T("点击最小化按钮时隐藏窗口。取消勾选后，窗口保留在任务栏。","Hide the window when minimized. Turn this off to keep it on the taskbar."));
        string closeLabel=Lang.T("点击 × 时","When closing");
        Caption(page,closeLabel,498,131,142,34,15,Ink,true);
        closeChoice=At(page,new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Font=Face(14),AccessibleName=closeLabel},644,135,274,33);
        closeChoice.Items.AddRange(new object[]{Lang.T("每次询问","Ask every time"),Lang.T("保留在托盘","Keep in tray"),Lang.T("退出程序","Exit Guardian")});
        Caption(page,Lang.T("选「每次询问」可恢复关闭提示。右键托盘图标始终可以退出。","Choose Ask every time to restore the prompt. You can always exit from the tray menu."),498,169,422,46,13,Slate).TextAlign=ContentAlignment.TopLeft;
        var note=Block(page,19,222,910,85,Color.FromArgb(239,247,250));
        settingsFeedback=Caption(note,"",16,6,686,35,14,Teal,true);
        Caption(note,Lang.T("双击托盘图标或重新打开程序可返回主窗口。自动备份任务独立运行。","Double-click the tray icon or reopen Guardian to return. Auto backup runs separately."),16,42,698,32,13,Slate);
        hideNow=ActionButton(note,Lang.T("立即收进托盘","Hide to tray now"),715,21,178,42,Teal,White,(o,e)=>Hide());
        launchOnLogin.Click+=(o,e)=>ChangeStartup();
        loginInTray.Click+=SaveOptions;minimizeToTray.Click+=SaveOptions;closeChoice.SelectionChangeCommitted+=SaveOptions;
        Resize+=(o,e)=>{if(!closing&&!restoringWindow&&windowOptions.MinimizeToTray&&WindowState==FormWindowState.Minimized)Hide();};
        FormClosing+=ClosingDashboard;
    }
    void RefreshWindowOptions(){
        shortcutState=windowOptions.Startup==null?StartupState.Off:windowOptions.Startup.Read();
        loginInTray.Checked=windowOptions.StartInTray;
        minimizeToTray.Checked=windowOptions.MinimizeToTray;
        closeChoice.SelectedIndex=(int)windowOptions.OnClose;
        launchOnLogin.Checked=shortcutState==StartupState.Current||shortcutState==StartupState.OtherCopy;
        launchOnLogin.Enabled=shortcutState!=StartupState.Conflict&&shortcutState!=StartupState.Unavailable;
        loginInTray.Enabled=launchOnLogin.Checked;
        string status;
        switch(shortcutState){
            case StartupState.Current:status=Lang.T("已添加自启快捷方式。请确保 Windows 允许此启动项。","Startup shortcut added. Windows must allow this startup app.");break;
            case StartupState.OtherCopy:status=Lang.T("自启指向另一目录。关闭再开启可切换到此目录。","Another copy starts at sign-in. Switch off, then on to use this copy.");break;
            case StartupState.Conflict:status=Lang.T("同名快捷方式不属于 Guardian，已保留。","An unrelated shortcut has the same name. It was left intact.");break;
            case StartupState.Unavailable:status=Lang.T("暂时无法读取启动项，仍可设置窗口行为。","Cannot read the startup shortcut. Window settings are still available.");break;
            default:status=Lang.T("开机自启已关闭。设置更改后自动保存。","Startup is off. Changes are saved automatically.");break;
        }
        settingsFeedback.Text=status;
        settingsFeedback.ForeColor=shortcutState==StartupState.Current||shortcutState==StartupState.Off?Teal:Amber;
    }
    void ChangeStartup(){
        try{if(windowOptions.Startup!=null)windowOptions.Startup.Change(launchOnLogin.Checked,shortcutState);}
        catch(Exception ex){App.Error(new IOException(Lang.T("未能更改开机自启。请检查 Windows 启动文件夹。\r\n","Could not change startup. Check the Windows Startup folder.\r\n")+ex.Message));}
        finally{RefreshWindowOptions();}
    }
    void SaveOptions(object sender,EventArgs e){
        SaveWindowOptions(loginInTray.Checked,minimizeToTray.Checked,(CloseAction)closeChoice.SelectedIndex);
    }
    void SaveWindowOptions(bool start,bool minimize,CloseAction closingAction){
        try{windowOptions.Save(start,minimize,closingAction);}
        catch(Exception ex){App.Error(new IOException(Lang.T("设置保存失败，已保留原选择。\r\n","Could not save settings. Previous choices retained.\r\n")+ex.Message));}
        finally{RefreshWindowOptions();}
    }
}
}
