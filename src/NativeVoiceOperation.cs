using System;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Speech.Recognition;
using System.Speech.Synthesis;
using System.Threading;
using System.Threading.Tasks;
using UltimateAI.Benchmark;

// Setup, cancellation and COM disposal run on the same owned MTA thread,
// never from a SpeechRecognized or RecognizeCompleted callback.
internal sealed class NativeVoiceOperation {
 readonly object callbacks=new object();
 readonly VoiceSignals signals=new VoiceSignals();
 readonly TaskCompletionSource<ExitProof> first=new TaskCompletionSource<ExitProof>(TaskCreationOptions.RunContinuationsAsynchronously);
 readonly TaskCompletionSource<ExitProof> final=new TaskCompletionSource<ExitProof>(TaskCreationOptions.RunContinuationsAsynchronously);
 readonly CancellationToken cancel;
 readonly Func<bool> scopeCurrent;
 readonly bool syntheticSource;
 SpeechRecognitionEngine engine;
 MemoryStream tape;
 bool creating,attempted;
 internal NativeVoiceOperation(CancellationToken cancel,bool syntheticSource,Func<bool> scopeCurrent){this.cancel=cancel;this.syntheticSource=syntheticSource;this.scopeCurrent=scopeCurrent;}
 internal Task<ExitProof> Initial{get{return first.Task;}}
 internal Task<ExitProof> Final{get{return final.Task;}}
 internal bool Failed{get;private set;}
 internal bool TimedOut{get;private set;}
 internal void Start(){
  var owner=new Thread(Run){IsBackground=true,Name="Ultimate AI local dictation"};
  try{owner.SetApartmentState(ApartmentState.MTA);}
  catch(Exception){Failed=true;Complete(ExitProof.NeverStarted);return;}
  try{owner.Start();}
  catch(Exception){Failed=true;Complete(ExitProof.Unknown);}
 }
 internal void Stop(){signals.Stop();}
 internal bool TryTake(string current,string original,out string result){return signals.TryTake(current,original,out result);}
 void Complete(ExitProof proof){first.TrySetResult(proof);final.TrySetResult(proof);}
 void Run(){
  try{
   RequireCurrent();
   var info=SpeechRecognitionEngine.InstalledRecognizers().FirstOrDefault(r=>r.Culture.Name=="en-US");
   if(info==null)throw new InvalidOperationException();
   creating=true;engine=new SpeechRecognitionEngine(info);creating=false;
   engine.LoadGrammar(new DictationGrammar());engine.InitialSilenceTimeout=TimeSpan.FromSeconds(8);engine.BabbleTimeout=TimeSpan.FromSeconds(8);
#if ULTIMATEAI_QA
   if(syntheticSource){
    tape=new MemoryStream();
    using(var speech=new SpeechSynthesizer()){speech.SelectVoice("Microsoft Zira Desktop");speech.SetOutputToWaveStream(tape);speech.Speak("open the image studio");speech.SetOutputToNull();}
    tape.Position=0;engine.SetInputToWaveStream(tape);
   }else
#endif
   {
    if(syntheticSource)throw new InvalidOperationException("Voice fixture is not enabled.");
    RequireCurrent();
    engine.SetInputToDefaultAudioDevice();
   }
   engine.SpeechRecognized+=Recognized;
   engine.RecognizeCompleted+=Completed;
   RequireCurrent();
   attempted=true; // An exception from the native invocation alone is not proof of no start.
   engine.RecognizeAsync(RecognizeMode.Single);
   var watch=Stopwatch.StartNew();
   while(!signals.Terminal.IsCompleted&&watch.ElapsedMilliseconds<10000){RequireCurrent();signals.Terminal.Wait(100,cancel);}
   if(!signals.Terminal.IsCompleted){TimedOut=true;Stop();}
  }catch(OperationCanceledException){Stop();}
  catch(Exception){Failed=true;Stop();}
  finally{
   ExitProof proof=ExitProof.Unknown;
   try{
    if(attempted){
     if(!signals.Terminal.IsCompleted){
      Stop();
      try{engine.RecognizeAsyncCancel();}catch(Exception){Failed=true;}
      if(!signals.Terminal.Wait(2200)){
       // Incomplete proof: UI may return, but this thread and engine stay owned.
       first.TrySetResult(ExitProof.Unknown);
       signals.Terminal.GetAwaiter().GetResult();
      }
     }
     if(signals.TryDispose(DetachAndDispose))proof=ExitProof.VerifiedExited;
    }else if(!creating){
     DetachAndDispose();proof=ExitProof.NeverStarted;
    }
   }catch(Exception){Failed=true;}
   Complete(proof);
  }
 }
 void RequireCurrent(){
  cancel.ThrowIfCancellationRequested();
  if(scopeCurrent==null||!scopeCurrent())throw new OperationCanceledException(cancel);
 }
 void Recognized(object sender,SpeechRecognizedEventArgs e){
  lock(callbacks){if(e.Result!=null&&e.Result.Confidence>=0.35f)signals.Recognized(e.Result.Text);}
 }
 void Completed(object sender,RecognizeCompletedEventArgs e){
  lock(callbacks){if(e.Error!=null)Failed=true;signals.Completed(e.Cancelled,e.Error!=null);}
 }
 void DetachAndDispose(){
  // Synchronize with callback bodies; after detach no consumer can use the engine.
  lock(callbacks){
   if(engine!=null){engine.SpeechRecognized-=Recognized;engine.RecognizeCompleted-=Completed;}
  }
  if(engine!=null){engine.Dispose();engine=null;}
  if(tape!=null){tape.Dispose();tape=null;}
 }
}
