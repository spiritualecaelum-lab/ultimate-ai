using System;
using UltimateAI.Benchmark.Dormant;

namespace UltimateAI.Benchmark {
 internal sealed class BenchmarkExecutionResult {
  internal readonly BenchmarkRunProof Proof;
  internal readonly BenchmarkReceipt Receipt;
  BenchmarkExecutionResult(BenchmarkRunProof proof,BenchmarkReceipt receipt=null){Proof=proof;Receipt=receipt;}
  internal static BenchmarkExecutionResult Unknown(){return new BenchmarkExecutionResult(BenchmarkRunProof.Unknown);}
  internal static BenchmarkExecutionResult Retired(){return new BenchmarkExecutionResult(BenchmarkRunProof.RetiredWithoutResult);}
  internal static BenchmarkExecutionResult Verified(BenchmarkReceipt receipt){
   return receipt==null?Retired():new BenchmarkExecutionResult(BenchmarkRunProof.RetiredWithVerifiedResult,receipt);
  }
 }
 internal sealed class BenchmarkFinish {
  internal readonly BenchmarkStage Stage;
  internal readonly BenchmarkReceipt Receipt;
  internal BenchmarkFinish(BenchmarkStage stage,BenchmarkReceipt receipt=null){
   Stage=stage;Receipt=stage==BenchmarkStage.Verified?receipt:null;
  }
 }
 internal sealed class BenchmarkReceipt {
  internal sealed class Measurement {
   internal readonly string Phase;
   internal readonly double? TokensPerSecond,IndividualTokensPerSecond;
   internal readonly int? InputTokens,GeneratedTokens;
   internal Measurement(string phase,double? comparable,double? individual,int? input,int? output){
    Phase=phase;TokensPerSecond=comparable;IndividualTokensPerSecond=individual;InputTokens=input;GeneratedTokens=output;
   }
  }
  readonly Measurement[] rows;
  BenchmarkReceipt(Measurement[] rows){this.rows=rows;}
  internal Measurement[] ReadRows(){return (Measurement[])rows.Clone();}
  internal const string Runtime="b13559";
  internal static BenchmarkReceipt FromNative(Result result){
   if(result==null||result.Status!=State.Ok||result.Origin!=RunOrigin.PublisherMatchedLocal||result.Rows==null||result.Rows.Length!=4)return null;
   var copy=new Measurement[4];
   bool comparable=true;
   int? sharedInput=null,sharedOutput=null;
   for(int i=0;i<4;i++){
    var row=result.Rows[i];
    if(row==null||row.phase!=((Phase)i).ToString())return null;
    if(row.inputEvidence!="PinnedNumericVectorPlusReportedInputCount")return null;
    var input=Count(row.reportedInputTokens,128);
    var output=Count(row.generatedTokens,16);
    if(!input.HasValue||input.Value==0)return null;
    if(i==0){sharedInput=input;sharedOutput=output;}
    if(input!=sharedInput||!output.HasValue||output!=sharedOutput||row.throughputComparability!="EqualReportedTokenCounts"||
      !Rate(row.individualBackendTokensPerSecond).HasValue||Rate(row.backendTokensPerSecond)!=Rate(row.individualBackendTokensPerSecond))
     comparable=false;
    copy[i]=new Measurement(row.phase,Rate(row.backendTokensPerSecond),Rate(row.individualBackendTokensPerSecond),input,output);
   }
   if(!comparable)for(int i=0;i<copy.Length;i++){var r=copy[i];copy[i]=new Measurement(r.Phase,null,r.IndividualTokensPerSecond,r.InputTokens,r.GeneratedTokens);}
   return new BenchmarkReceipt(copy);
  }
  static double? Rate(double? rate){
   return rate.HasValue&&!Double.IsNaN(rate.Value)&&!Double.IsInfinity(rate.Value)&&rate.Value>=0&&rate.Value<=100000?rate:null;
  }
  static int? Count(int? value,int maximum){return value.HasValue&&value.Value>=0&&value.Value<=maximum?value:null;}
 }
}
