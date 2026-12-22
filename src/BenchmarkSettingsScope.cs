using System;

namespace UltimateAI.Benchmark {
 // Native state for the trusted Settings view. Text is a one-view correlation
 // token, never authorization. View tokens cannot substitute for OS epochs.
 internal sealed class BenchmarkSettingsScope {
  readonly object sync=new object();
  Ticket active;
  internal sealed class Ticket {
   internal readonly string Request;
   internal readonly int OwnerGeneration;
   internal Ticket(string request,int generation){Request=request;OwnerGeneration=generation;}
  }
  internal Ticket Enter(string request,int generation){
   if(!ModelChecksum.Token(request))return null;
   lock(sync){
    if(active!=null&&active.Request==request&&active.OwnerGeneration==generation)return active;
    return active=new Ticket(request,generation);
   }
  }
  internal bool Current(Ticket ticket,int generation){
   lock(sync)return ticket!=null&&ReferenceEquals(ticket,active)&&ticket.OwnerGeneration==generation;
  }
  internal bool Leave(string request){
   lock(sync){
    if(active==null||active.Request!=request)return false;
    active=null;return true;
   }
  }
  internal void Revoke(){lock(sync)active=null;}
  internal BenchmarkReceipt TakeReceipt(Ticket ticket,int generation,BenchmarkFinish finish){
   // A future owner calls this on its UI thread after rechecking actual
   // visibility; an invalidated/replaced scope never receives old rows.
   lock(sync){
    if(ticket==null||!ReferenceEquals(ticket,active)||ticket.OwnerGeneration!=generation||
       finish==null||finish.Stage!=BenchmarkStage.Verified||finish.Receipt==null)return null;
    active=null;return finish.Receipt;
   }
  }
 }
}
