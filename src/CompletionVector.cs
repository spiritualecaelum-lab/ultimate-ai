using System;
using System.Globalization;
using System.Text;
namespace UltimateAI.Benchmark.Dormant {
 // Pinned b13559/6a72ead81 server-common.cpp (numeric-array branch):
 // direct get<llama_tokens>() -> server_tokens(tmp,false), not tokenization.
 // This immutable envelope is the sole /completion producer. Receipts prove
 // exact integer-vector bytes were sent, not what the device actually evaluated.
 internal sealed class CompletionVector {
  readonly int[] ids;
  internal CompletionVector(int[] tokens){
   if(tokens==null||tokens.Length<1||tokens.Length>128)throw new ArgumentException("Expected a bounded integer prompt vector.","tokens");
   ids=(int[])tokens.Clone();foreach(var id in ids)if(id<0)throw new ArgumentException("Negative prompt token ID.","tokens");
  }
  internal int Count{get{return ids.Length;}}
  internal byte[] Encode(){
   var text=new StringBuilder("{\"prompt\":[");
   for(int i=0;i<ids.Length;i++){if(i>0)text.Append(',');text.Append(ids[i].ToString(CultureInfo.InvariantCulture));}
   text.Append("],\"n_predict\":16,\"seed\":42,\"temperature\":0,\"top_k\":0,\"top_p\":1,\"min_p\":0,\"repeat_penalty\":1,\"samplers\":[\"temperature\"],\"cache_prompt\":false,\"ignore_eos\":false,\"stream\":false,\"return_tokens\":false}");
   return Encoding.UTF8.GetBytes(text.ToString());
  }
 }
}
