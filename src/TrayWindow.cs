using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

internal sealed partial class ReferenceWindow {
 NotifyIcon trayIcon;
 ContextMenuStrip trayMenu;
 ToolStripMenuItem trayOpenItem, trayExitItem;
 bool trayExitRequested, trayHidden;
 CancellationTokenSource trayDictation;

 void AttachTrayIcon(){
  AttachBenchmarkSettingsLifecycle();
  if(captureDir!=null)return;
  trayOpenItem=new ToolStripMenuItem("Open Ultimate AI");
  trayOpenItem.Click+=(s,e)=>RestoreFromTray();
  trayExitItem=new ToolStripMenuItem("Exit");
  trayExitItem.Click+=(s,e)=>ExitUltimateAi();
  trayMenu=new ContextMenuStrip();
  trayMenu.Items.Add(trayOpenItem);
  trayMenu.Items.Add(new ToolStripSeparator());
  trayMenu.Items.Add(trayExitItem);
  trayIcon=new NotifyIcon{Text="Ultimate AI",Icon=Icon??SystemIcons.Application,ContextMenuStrip=trayMenu};
  trayIcon.MouseClick+=(s,e)=>HandleTrayOpenClick(e.Button,RestoreFromTray);
  Shown+=(s,e)=>{if(trayIcon!=null)trayIcon.Visible=true;};
 }

 internal void StartInTray(){
  // Create the hidden native HWND for single-instance and deliberate hotkey
  // messages. ApplicationContext (without a MainForm) does not show it.
  trayHidden=true;
  var hiddenHandle=Handle;
  if(trayIcon!=null)trayIcon.Visible=true;
 }

 internal static void HandleTrayOpenClick(MouseButtons button,Action open){
  if(button==MouseButtons.Left)open();
 }
 internal void RestoreFromTray(){
  if(IsDisposed||Disposing||trayExitRequested)return;
  trayHidden=false;
  if(!Visible)Show();
  if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;
  Activate();
 }
 void ExitUltimateAi(){
  if(IsDisposed||Disposing)return;
  trayExitRequested=true;
  Close();
 }
 void CancelTrayDictation(){
  if(trayDictation!=null&&!trayDictation.IsCancellationRequested){trayDictation.Cancel();VoiceStatus("Stopping local dictation.",false);}
 }
 internal static bool ShouldHideToTray(CloseReason reason,bool exitRequested,bool hasTray){
  return hasTray&&!exitRequested&&reason==CloseReason.UserClosing;
 }
 protected override void OnFormClosing(FormClosingEventArgs e){
  RevokeBenchmarkSettings();
  if(ShouldHideToTray(e.CloseReason,trayExitRequested,trayIcon!=null)){
   e.Cancel=true;
   // Do not call base: the real shutdown handlers would cancel jobs and dispose
   // timers. Stop only the privacy-sensitive session while hidden.
   if(!trayHidden){
    trayHidden=true;
    PartnerStop();
    CancelTrayDictation();
    ReleaseStartupSurface();
    Hide();
   }
   return;
  }
  CancelTrayDictation();
  if(e.CloseReason==CloseReason.UserClosing&&WaitForCaptureExit()){e.Cancel=true;return;}
  base.OnFormClosing(e);
 }
 protected override void OnFormClosed(FormClosedEventArgs e){
  try{base.OnFormClosed(e);}
  finally{
   if(trayIcon!=null){
    trayIcon.Visible=false;
    trayIcon.Dispose();
    trayIcon=null;
   }
   if(trayMenu!=null){trayMenu.Dispose();trayMenu=null;}
  }
 }
}
