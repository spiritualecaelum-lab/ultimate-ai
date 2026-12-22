using System;
using System.Threading.Tasks;
using UltimateAI.Benchmark;

// One receipt per Studio queue claim, independent of user cancellation.
// Nothing in this type reads user files or creates processes.
internal sealed class StudioNativeReceipt {
 ExitProof proof=ExitProof.NeverStarted;
 internal ExitProof Proof {get{return proof;}}
 internal void BeforeLaunch(){
  if(proof!=ExitProof.NeverStarted)throw new InvalidOperationException("The Studio worker already attempted to start.");
  // A thrown or nullable Process.Start does not prove that no child started.
  proof=ExitProof.Unknown;
 }
 internal async Task VerifyAfterAttempt(bool rootHandleCaptured,Func<Task> finishProcessTree){
  if(proof!=ExitProof.Unknown||finishProcessTree==null)throw new StudioQuiescenceException();
  await finishProcessTree();
  if(!rootHandleCaptured)throw new StudioQuiescenceException();
  proof=ExitProof.VerifiedExited;
 }
}
