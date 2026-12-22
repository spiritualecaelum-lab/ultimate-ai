using System;
using System.IO;
using System.Globalization;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace UltimateAI.Benchmark.Dormant {
 // Dormant until the private native launcher gives it a pinned process/lease.
 // The app does not construct this class or expose an IPC operation for it.
 internal sealed class ExactLoopback {
  readonly int port,pid;
  readonly string key;
  readonly object worker;
  internal ExactLoopback(int port,int pid,string key,object worker){
   if(port<1||port>65535||pid<1||!Key(key)||worker==null)throw new ArgumentException();
   this.port=port;this.pid=pid;this.key=key;this.worker=worker;
  }
  static bool Key(string k){
   if(k==null||k.Length!=64)return false;
   foreach(char ch in k)if(!(ch>='0'&&ch<='9')&&!(ch>='a'&&ch<='f'))return false;
   return true;
  }
  static string PathFor(EngineRoute route){
   switch(route){
    case EngineRoute.Health:return "/health";case EngineRoute.Properties:return "/props";
    case EngineRoute.Tokenize:return "/tokenize";case EngineRoute.Completion:return "/completion";
    default:throw new ArgumentOutOfRangeException("route");
   }
  }
  internal async Task<Reply> LocalRequest(EngineRoute route,object body,object request,Func<bool> current,CancellationToken cancel){
   var path=PathFor(route);bool post=route==EngineRoute.Completion||route==EngineRoute.Tokenize;
   if(current==null||request==null||post!=(body!=null))throw new ArgumentException();
   var vector=body as CompletionVector;
   if(route==EngineRoute.Completion&&vector==null)throw new IOException("Completion requires the exact numeric envelope.");
   int max=route==EngineRoute.Health?8192:route==EngineRoute.Properties?65536:32768;
   using(var deadline=CancellationTokenSource.CreateLinkedTokenSource(cancel))
   using(var client=new TcpClient(AddressFamily.InterNetwork)){
    deadline.CancelAfter(TimeSpan.FromSeconds(route==EngineRoute.Completion?20:3));
    var ct=deadline.Token;
    using(ct.Register(()=>{try{client.Close();}catch(SocketException){}catch(ObjectDisposedException){}})){
     ct.ThrowIfCancellationRequested();if(!current())return null;
     try{
      await client.ConnectAsync(IPAddress.Loopback,port).ConfigureAwait(false);
      var local=client.Client.LocalEndPoint as IPEndPoint;var remote=client.Client.RemoteEndPoint as IPEndPoint;
      ct.ThrowIfCancellationRequested();
      // No request bytes are emitted until both the lease/listener check AND
      // the owned accepted connection's exact reverse tuple succeed.
      if(local==null||remote==null||!local.Address.Equals(IPAddress.Loopback)||!remote.Address.Equals(IPAddress.Loopback)||
        remote.Port!=port||!AcceptedBy(port,local.Port,pid)||!current())return null;
      var serializer=new JavaScriptSerializer{MaxJsonLength=max,RecursionLimit=10};
      var payload=vector!=null?vector.Encode():post?Encoding.UTF8.GetBytes(serializer.Serialize(body)):new byte[0];
      if(payload.Length>8192)throw new IOException("Oversized fixed calibration payload.");
      string head=(post?"POST ":"GET ")+path+" HTTP/1.1\r\nHost: 127.0.0.1:"+port.ToString(CultureInfo.InvariantCulture)+
       "\r\nAuthorization: Bearer "+key+"\r\nConnection: close\r\n"+(post?"Content-Type: application/json\r\nContent-Length: "+
         payload.Length.ToString(CultureInfo.InvariantCulture)+"\r\n":"")+"\r\n";
      var header=Encoding.ASCII.GetBytes(head);
      ct.ThrowIfCancellationRequested();if(!current())return null;
      var socket=client.GetStream();
      await socket.WriteAsync(header,0,header.Length,ct).ConfigureAwait(false);
      if(post)await socket.WriteAsync(payload,0,payload.Length,ct).ConfigureAwait(false);
      var parsed=ParseHeader(await ReadHeader(socket,ct).ConfigureAwait(false),max);
      if(parsed==null)return null;
      if(parsed.Status!=200)return new Reply(worker,request,parsed.Status);
      var bytes=new byte[parsed.Length];int count=0;
      while(count<bytes.Length){
       int n=await socket.ReadAsync(bytes,count,bytes.Length-count,ct).ConfigureAwait(false);
       if(n<=0)throw new IOException("Incomplete worker receipt.");count+=n;
      }
      ct.ThrowIfCancellationRequested();if(!current())return null;
      var json=serializer.DeserializeObject(new UTF8Encoding(false,true).GetString(bytes)) as Dictionary<string,object>;
      return json==null?null:new Reply(worker,request,200,json,vector);
     }catch(SocketException){return null;}catch(IOException){return null;}catch(ObjectDisposedException){ct.ThrowIfCancellationRequested();return null;}
    }
   }
  }
  internal sealed class Header {
   internal int Status,Length;
  }
  internal static Header ParseHeader(string input,int max){
   if(input==null||input.Length>8192||!input.EndsWith("\r\n\r\n",StringComparison.Ordinal))return null;
   var lines=input.Substring(0,input.Length-4).Split(new[]{"\r\n"},StringSplitOptions.None);
   var p=lines[0].Split(' ');
   int status;
   if(p.Length<2||p[0]!="HTTP/1.1"||p[1].Length!=3||!Int32.TryParse(p[1],NumberStyles.None,CultureInfo.InvariantCulture,out status)||status<100||status>599)return null;
   var matched=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   int length=-1;bool json=false;
   for(int i=1;i<lines.Length;i++){
    var s=lines[i];int colon=s.IndexOf(':');
    if(colon<1||s[0]==' '||s[0]=='\t')return null;
    string name=s.Substring(0,colon);string value=s.Substring(colon+1).Trim();
    foreach(char c in name)if(!(Char.IsLetterOrDigit(c)||c=='-'))return null;
    if(name.Equals("Transfer-Encoding",StringComparison.OrdinalIgnoreCase)||name.Equals("Content-Encoding",StringComparison.OrdinalIgnoreCase))return null;
    if(name.Equals("Content-Length",StringComparison.OrdinalIgnoreCase)){
     if(!matched.Add(name)||!Int32.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out length)||length<0||length>max)return null;
    }else if(name.Equals("Content-Type",StringComparison.OrdinalIgnoreCase)){
     if(!matched.Add(name))return null;json=value.Split(';')[0].Trim().Equals("application/json",StringComparison.OrdinalIgnoreCase);
    }
   }
   if(status==200&&(length<=0||!json))return null;
   return new Header{Status=status,Length=Math.Max(0,length)};
  }
  static async Task<string> ReadHeader(NetworkStream io,CancellationToken ct){
   var b=new byte[1];var data=new StringBuilder();int tail=0;
   while(data.Length<8192){
    int n=await io.ReadAsync(b,0,1,ct).ConfigureAwait(false);if(n!=1)throw new IOException("Incomplete headers.");
    if((b[0]<32&&b[0]!=13&&b[0]!=10&&b[0]!=9)||b[0]>126)throw new IOException("Non-ASCII header.");
    data.Append((char)b[0]);tail=(tail<<8)|b[0];
    if(tail==0x0d0a0d0a)return data.ToString();
   }
   throw new IOException("Oversized headers.");
  }
  // IPv4 MIB_TCPROW_OWNER_PID, TCP_TABLE_OWNER_PID_ALL. Fail on
  // stale/missing rows instead of using the pre-connect listener as proof.
  static bool AcceptedBy(int server,int client,int pid){
   return PrivateWindowsPeer.AcceptedRows(PrivateWindowsPeer.Snapshot(2),server,client,pid);
  }
  static int Port(IntPtr b,int off){return Marshal.ReadByte(b,off)*256+Marshal.ReadByte(b,off+1);}
  [DllImport("iphlpapi.dll")] static extern uint GetExtendedTcpTable(IntPtr table,ref int length,bool sort,int family,int tableClass,uint reserved);
 }
}
