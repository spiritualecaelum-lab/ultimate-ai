using System;
using System.Collections.Generic;

namespace UltimateAI.Benchmark.Dormant {
 [Flags] internal enum SettingsField { None=0, Context=1, Limit=2, Seed=4, Temperature=8, TopK=16, TopP=32, MinP=64, RepeatPenalty=128,
  IgnoreEos=256, Samplers=512, CachePrompt=1024, MaxTokens=2048, Stream=4096 }
 internal struct SettingsFaults {
  internal SettingsField Missing,Malformed,Different;
  internal bool Pass{get{return (Missing|Malformed|Different)==SettingsField.None;}}
  internal string Diagnostic(){
   return "Missing: "+Missing+"; invalid type: "+Malformed+"; different: "+Different+".";
  }
 }
 internal static class Returns {
  internal static bool PropProfile(Dictionary<string,object> props){
   var build=Value(props,"build_info") as string;
   var d=Group(props,"default_generation_settings");
   return (build=="b13559-6a72ead81"||build=="b13559-6a72ead"||build=="b13559-"+Recipe.Commit)&&
      Whole(Value(props,"total_slots"),1)==1&&Whole(Value(d,"n_ctx"),512)==512;
  }
  internal static int[] Tokens(Dictionary<string,object> value){
   var tokens=Value(value,"tokens") as object[];
   if(tokens==null||tokens.Length<1||tokens.Length>128)return null;
   var result=new int[tokens.Length];
   for(int i=0;i<tokens.Length;i++){var n=Whole(tokens[i],Int32.MaxValue);if(!n.HasValue)return null;result[i]=n.Value;}
   return result;
  }
  internal static bool EqualTokens(int[] a,int[] b){
   if(a==null||b==null||a.Length!=b.Length)return false;
   for(int i=0;i<a.Length;i++)if(a[i]!=b[i])return false;
   return true;
  }
  internal static State Completed(Dictionary<string,object> json,int input,Phase phase,double wallMs,List<Row> rows){
   var g=Group(json,"generation_settings");var t=Group(json,"timings");
   if(!Boolean(Value(json,"stop"),true)||!Boolean(Value(json,"truncated"),false))return State.RequestFailed;
   var end=Value(json,"stop_type") as string;if(end!="eos"&&end!="limit")return State.RequestFailed;
   // Pinned b13559 "tokens_evaluated" is task token count, not a proof of
   // sampled/evaluated work. Optional timing/cache counters are not aliases.
   if(Whole(Value(json,"tokens_evaluated"),512)!=input)return State.InputDrift;
   if(!SettingsProfile(g).Pass)return State.RecipeDrift;
   int? n=Whole(Value(t,"predicted_n"),16);var elapsed=Number(Value(t,"predicted_ms"));
   double? rate=n>0&&elapsed>0&&elapsed<=wallMs?(double?)n.Value*1000.0/elapsed.Value:null;
   var stated=Number(Value(t,"predicted_per_second"));
   if(rate.HasValue&&(Double.IsInfinity(rate.Value)||(stated.HasValue&&Math.Abs(stated.Value-rate.Value)>Math.Max(0.01,rate.Value*0.005))))rate=null;
   rows.Add(new Row{phase=phase.ToString(),generatedTokens=n,reportedInputTokens=input,individualBackendTokensPerSecond=rate,firstVisibleTextMs=null,ttftMs=null});
   return State.Ok;
  }
  internal static SettingsFaults CompletionFaults(Dictionary<string,object> json){return SettingsProfile(Group(json,"generation_settings"));}
  static SettingsFaults SettingsProfile(Dictionary<string,object> g){
   var f=new SettingsFaults();
   // Exact b13559 computes /props.context from the pinned worker's actual slot.
   // task_params::to_json omits context. Callers must prevalidate /props on
   // the same owned worker. A contradictory optional echo still fails.
   ExpectNumber(ref f,g,"n_ctx",SettingsField.Context,512,true,false);
   ExpectNumber(ref f,g,"n_predict",SettingsField.Limit,16,true,true);
   ExpectNumber(ref f,g,"seed",SettingsField.Seed,42,true,true);
   ExpectNumber(ref f,g,"temperature",SettingsField.Temperature,0,false,true);
   ExpectNumber(ref f,g,"top_k",SettingsField.TopK,0,true,true);
   ExpectNumber(ref f,g,"top_p",SettingsField.TopP,1,false,true);
   ExpectNumber(ref f,g,"min_p",SettingsField.MinP,0,false,true);
   ExpectNumber(ref f,g,"repeat_penalty",SettingsField.RepeatPenalty,1,false,true);
   ExpectNumber(ref f,g,"max_tokens",SettingsField.MaxTokens,16,true,false);
   ExpectBoolean(ref f,g,"ignore_eos",SettingsField.IgnoreEos,false,true);
   ExpectBoolean(ref f,g,"cache_prompt",SettingsField.CachePrompt,false,false);
   ExpectBoolean(ref f,g,"stream",SettingsField.Stream,false,false);
   object raw;
   if(g==null||!g.TryGetValue("samplers",out raw))f.Missing|=SettingsField.Samplers;
   else{
    var a=raw as object[];
    if(a==null)f.Malformed|=SettingsField.Samplers;
    else if(a.Length!=1)f.Different|=SettingsField.Samplers;
    else if(!(a[0] is string))f.Malformed|=SettingsField.Samplers;
    else if(!String.Equals((string)a[0],"temperature",StringComparison.Ordinal))f.Different|=SettingsField.Samplers;
   }
   return f;
  }
  static void ExpectNumber(ref SettingsFaults f,Dictionary<string,object> g,string name,SettingsField field,double wanted,bool whole,bool needed){
   object raw;
   if(g==null||!g.TryGetValue(name,out raw)){if(needed)f.Missing|=field;return;}
   double? observed=Number(raw);
   if(!observed.HasValue||(whole&&Math.Floor(observed.Value)!=observed.Value)){f.Malformed|=field;return;}
   if(observed.Value!=wanted)f.Different|=field;
  }
  static void ExpectBoolean(ref SettingsFaults f,Dictionary<string,object> g,string name,SettingsField field,bool wanted,bool needed){
   object raw;
   if(g==null||!g.TryGetValue(name,out raw)){if(needed)f.Missing|=field;return;}
   if(!(raw is bool)){f.Malformed|=field;return;}
   if((bool)raw!=wanted)f.Different|=field;
  }
  internal static void MarkComparability(List<Row> rows,RunMode mode,RunOrigin origin){
   if(rows==null||rows.Count==0)return;
   string label="NoComparableThroughput";
   if(origin==RunOrigin.Synthetic)label="Synthetic";
   else if(mode==RunMode.CalibrationAA)label="CalibrationOnly";
   else if(rows.Exists(r=>r.reportedInputTokens!=rows[0].reportedInputTokens))label="NotComparableDifferentInputCounts";
   else if(rows.Exists(r=>!r.generatedTokens.HasValue))label="NotComparableUnknownOutputCounts";
   else if(rows.Exists(r=>r.generatedTokens!=rows[0].generatedTokens))label="NotComparableDifferentOutputCounts";
   else if(rows.Exists(r=>!r.individualBackendTokensPerSecond.HasValue))label="NotComparableMissingTiming";
   else label="EqualReportedTokenCounts";
   foreach(var row in rows){
    row.inputEvidence=origin==RunOrigin.Synthetic?"Synthetic":"PinnedNumericVectorPlusReportedInputCount";
    row.throughputComparability=label;
    // Preserve individual timing, but make the old comparative field null
    // unless both report the same counts and all timing samples are usable.
    row.backendTokensPerSecond=label=="EqualReportedTokenCounts"?row.individualBackendTokensPerSecond:null;
   }
  }
  static bool Boolean(object input,bool want){return input is bool&&(bool)input==want;}
  static Dictionary<string,object> Group(Dictionary<string,object> d,string name){return Value(d,name) as Dictionary<string,object>;}
  static object Value(Dictionary<string,object> d,string name){object o;return d!=null&&d.TryGetValue(name,out o)?o:null;}
  static double? Number(object input){
   double d;
   if(input is int)d=(int)input;else if(input is long)d=(long)input;
   else if(input is decimal)d=(double)(decimal)input;else if(input is double)d=(double)input;else return null;
   return Double.IsNaN(d)||Double.IsInfinity(d)?(double?)null:d;
  }
  static int? Whole(object input,int max){
   if(input is decimal){var d=(decimal)input;return d>=0&&d<=max&&Decimal.Truncate(d)==d?(int?)d:null;}
   var n=Number(input);return n.HasValue&&n.Value>=0&&n.Value<=max&&Math.Floor(n.Value)==n.Value?(int?)n.Value:null;
  }
 }
}
