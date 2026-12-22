using System;
using System.IO;

internal static class TextWorkerIdentity {
 internal static bool IsVerified(int port,int pid,Func<bool> workerAlive,Func<int,int,bool> ownsLoopbackListener) {
  if(port<1||port>65535||pid<1||workerAlive==null||ownsLoopbackListener==null)return false;
  try{return workerAlive()&&ownsLoopbackListener(port,pid)&&workerAlive();}
  catch(InvalidOperationException){return false;}
  catch(System.ComponentModel.Win32Exception){return false;}
  catch(DllNotFoundException){return false;}
  catch(EntryPointNotFoundException){return false;}
 }
 internal static void Require(bool verified) {
  if(!verified)throw new IOException("The local text model endpoint could not be verified.");
 }
}
