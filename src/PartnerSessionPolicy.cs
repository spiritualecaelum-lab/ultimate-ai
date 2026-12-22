using System;
using System.Threading;
using Microsoft.Win32;

internal enum PartnerScreenAccess { Unavailable, Safe, Protected }

internal struct PartnerScreenTarget {
 internal IntPtr Window;
 internal uint Pid;
 internal long ProcessStart;
 internal PartnerScreenAccess Access;
 internal bool Same(PartnerScreenTarget other){
  return Access==PartnerScreenAccess.Safe&&other.Access==PartnerScreenAccess.Safe&&Window!=IntPtr.Zero&&Pid!=0&&
   Window==other.Window&&Pid==other.Pid&&ProcessStart==other.ProcessStart;
 }
}

// OS callbacks can arrive off the UI thread. Revoke the current generation before
// scheduling the rest of the teardown, so an already completed I/O cannot publish.
internal sealed class PartnerSessionPolicy {
 const int Locked=1,Disconnected=2,LoggedOff=4;
 long state;
 internal bool Suspended { get {return (int)Interlocked.Read(ref state)!=0;} }
 internal int Generation { get {return (int)(Interlocked.Read(ref state)>>32);} }
 internal bool WindowSessionChanged(SessionSwitchReason reason){
  int set=0,clear=0;
  switch(reason){
   case SessionSwitchReason.SessionLock:set=Locked;break;
   case SessionSwitchReason.ConsoleDisconnect:
   case SessionSwitchReason.RemoteDisconnect:set=Disconnected;break;
   case SessionSwitchReason.SessionLogoff:set=LoggedOff;break;
   case SessionSwitchReason.SessionUnlock:clear=Locked;break;
   case SessionSwitchReason.ConsoleConnect:
   case SessionSwitchReason.RemoteConnect:clear=Disconnected;break;
   case SessionSwitchReason.SessionLogon:clear=Locked|Disconnected|LoggedOff;break;
   default:return false;
  }
  long old,next;
  do{
   old=Interlocked.Read(ref state);
   int flags=((int)old|set)&~clear;
   int generation=(int)(old>>32)+(set==0?0:1);
   next=((long)generation<<32)|(uint)flags;
  }while(Interlocked.CompareExchange(ref state,next,old)!=old);
  return set!=0; // Reconnection permits a deliberate new Start only.
 }
 internal bool IsCurrent(int stamp){
  var snapshot=Interlocked.Read(ref state);
  return (int)snapshot==0&&(int)(snapshot>>32)==stamp;
 }
}
