using System;
using System.Threading.Tasks;

namespace UltimateAI.Benchmark {
 // Native-only lifecycle connection. No WebView route calls Start in this
 // build. An immutable trusted profile supplies the single controller factory.
 internal sealed class BenchmarkOwnerCoordinator {
  readonly object sync=new object();
  readonly BenchmarkSettingsScope settings;
  readonly Func<int> generation;
  readonly Func<Func<bool>,NativeBenchmarkController> create;
  Pending active;
  NativeBenchmarkController retainedQuarantine;
  sealed class Pending {
   internal readonly BenchmarkSettingsScope.Ticket View;
   internal NativeBenchmarkController Controller;
   internal bool Revoked;
   internal Pending(BenchmarkSettingsScope.Ticket view){View=view;}
  }
  internal BenchmarkOwnerCoordinator(BenchmarkSettingsScope settings,Func<int> generation,Func<Func<bool>,NativeBenchmarkController> create){
   if(settings==null||generation==null)throw new ArgumentNullException();
   this.settings=settings;this.generation=generation;this.create=create;
  }
  bool ScopeCurrent(Pending pending){
   lock(sync){
    return ReferenceEquals(active,pending)&&!pending.Revoked&&settings.Current(pending.View,generation());
   }
  }
  internal void Leave(string request){
   Pending pending;NativeBenchmarkController controller;
   lock(sync){
    if(!settings.Leave(request))return;
    pending=active;
    if(pending==null||pending.View.Request!=request)return;
    pending.Revoked=true;controller=pending.Controller;
   }
   if(controller!=null)controller.Revoke();
  }
  internal void Revoke(){
   NativeBenchmarkController controller;
   lock(sync){
    settings.Revoke();if(active==null)return;
    active.Revoked=true;controller=active.Controller;
   }
   if(controller!=null)controller.Revoke();
  }
  internal bool Stop(BenchmarkSettingsScope.Ticket view){
   NativeBenchmarkController controller;
   lock(sync){
    if(active==null||!ReferenceEquals(active.View,view)||active.Revoked)return false;
    active.Revoked=true;controller=active.Controller;
   }
   if(controller!=null)controller.Revoke();
   return true;
  }
  internal async Task<BenchmarkFinish> Start(BenchmarkSettingsScope.Ticket view){
   Pending pending;
   lock(sync){
    if(retainedQuarantine!=null)return new BenchmarkFinish(BenchmarkStage.Quarantined);
    if(active!=null)return new BenchmarkFinish(BenchmarkStage.Busy);
    if(!settings.Current(view,generation()))return new BenchmarkFinish(BenchmarkStage.Revoked);
    if(create==null)return new BenchmarkFinish(BenchmarkStage.Ineligible);
    active=pending=new Pending(view);
   }
   BenchmarkFinish finish;
   try{
    var bound=create(()=>ScopeCurrent(pending));
    lock(sync)pending.Controller=bound;
    finish=bound==null?new BenchmarkFinish(BenchmarkStage.Ineligible):
     !ScopeCurrent(pending)?new BenchmarkFinish(BenchmarkStage.Revoked):await bound.Start();
   }catch(Exception){finish=new BenchmarkFinish(pending.Controller==null?BenchmarkStage.Failed:BenchmarkStage.Quarantined);}
   lock(sync){
    if(finish.Stage==BenchmarkStage.Quarantined)retainedQuarantine=pending.Controller;
    bool valid=!pending.Revoked&&settings.Current(view,generation());
    active=null;
    if(finish.Stage==BenchmarkStage.Quarantined)return finish;
    if(!valid)return new BenchmarkFinish(BenchmarkStage.Revoked);
    if(finish.Stage!=BenchmarkStage.Verified)return finish;
    var receipt=settings.TakeReceipt(view,generation(),finish);
    return receipt!=null?new BenchmarkFinish(BenchmarkStage.Verified,receipt):new BenchmarkFinish(BenchmarkStage.Revoked);
   }
  }
 }
}
