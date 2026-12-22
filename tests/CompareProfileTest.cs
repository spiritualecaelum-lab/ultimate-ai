using System;
using UltimateAI.Benchmark;
using UltimateAI.Benchmark.Dormant;

internal static class CompareProfileTest {
 static void Require(bool good,string message){if(!good)throw new Exception(message);}
 static ModelArtifact Artifact(string digest,long bytes){
  return new ModelArtifact(digest,bytes,new object(),true,true,true,true);
 }
 static BenchmarkReleaseProfile Profile(bool verified,string a,long bytesA,string b,long bytesB){
  return BenchmarkReleaseProfile.AfterReleaseAcceptance(BenchmarkReleaseProfile.SourceContract,Recipe.Commit,Recipe.Id,verified,a,bytesA,b,bytesB);
 }
 public static void Main(){
  var a=new string('a',64);
  var b=new string('b',64);
  const long bytesA=100123,bytesB=200456;
  var release=BenchmarkReleaseProfile.Current(); Require(release!=null && release.Pair.Qualified("74a4da8c9fdbcd15bd1f6d01d621410d31c6fc00986f5eb687824e7b93d7a9db",491400032L) && release.Pair.Qualified("6a1a2eb6d15622bf3c96857206351ba97e1af16c30d7a74ee38970e434e9407e",1117320736L),"Release must only qualify the tested public pair.");
  Require(Profile(false,a,bytesA,b,bytesB)==null,"Unverified acceptance must fail.");
  Require(BenchmarkReleaseProfile.AfterReleaseAcceptance("wrong",Recipe.Commit,Recipe.Id,true,a,bytesA,b,bytesB)==null,"Contract mismatch accepted.");
  Require(BenchmarkReleaseProfile.AfterReleaseAcceptance(BenchmarkReleaseProfile.SourceContract,"wrong",Recipe.Id,true,a,bytesA,b,bytesB)==null,"Runtime mismatch accepted.");
  Require(BenchmarkReleaseProfile.AfterReleaseAcceptance(BenchmarkReleaseProfile.SourceContract,Recipe.Commit,"wrong",true,a,bytesA,b,bytesB)==null,"Recipe mismatch accepted.");
  Require(Profile(true,a,bytesA,b,Recipe.MaxFileBytes+1)==null,"Oversized model accepted.");
  Require(Profile(true,a,3,b,bytesB)==null,"Undersized model accepted.");
  Require(Profile(true,a,bytesA,a,bytesB)==null,"Duplicate digests accepted.");
  Require(Profile(true,"not a digest",bytesA,b,bytesB)==null,"Invalid digest accepted.");
  var p=Profile(true,a,bytesA,b,bytesB);
  Require(p!=null,"Synthetic pair lengths not carried.");
  Require(p.Pair.Qualified(a,bytesA)&&p.Pair.Qualified(b,bytesB),"Pair lost exact identities.");
  Require(p.Pair.NeededBytes==(ulong)bytesB+PinnedBenchmarkExecution.MemoryFloor,"Memory floor no longer follows larger model.");
  Require(!p.Pair.Qualified(a,bytesB)&&!p.Pair.Qualified(b,bytesA),"Swapped sizes accepted.");
  Require(p.Pair.IsFirstDiagnosticModel(Artifact(a,bytesA)),"Exact first role not eligible.");
  Require(!p.Pair.IsFirstDiagnosticModel(Artifact(b,bytesB)),"Second role accepted for diagnostic.");
  Require(!p.Pair.IsFirstDiagnosticModel(Artifact(a,bytesA+1)),"Incorrect first length accepted.");
  Require(!p.Pair.IsFirstDiagnosticModel(Artifact(b,bytesA)),"Incorrect first digest accepted.");
  Require(!p.Pair.IsFirstDiagnosticModel(null),"Missing first role accepted.");
  Console.WriteLine("PASS: native release profile accepts synthetic sizes in exact order and fails closed on identity/evidence mismatches.");
 }
}
