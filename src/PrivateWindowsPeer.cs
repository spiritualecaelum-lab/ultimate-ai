using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace UltimateAI.Benchmark.Dormant {
 internal static class PrivateWindowsPeer {
  const int Limit=1024*1024;
  const int Listen=2;
  const int Established=5;
  internal static bool ListenerOwned(int port,int pid){
   return ListenerRows(Snapshot(2),Snapshot(23),port,pid);
  }
  internal static int PickOnce(){
   var entropy=new byte[2];using(var rng=RandomNumberGenerator.Create())rng.GetBytes(entropy);
   int port=49152+((entropy[0]*256+entropy[1])&16383);
   if(!ListenerRows(Snapshot(2),Snapshot(23),port,0))throw new IOException("Private loopback port not clear.");
   // Snapshot is NOT authorization. The child must bind, and exactly owned
   // live listener + accepted reverse tuple must both pass before any bytes.
   return port;
  }
  internal static bool AcceptedRows(byte[] table,int server,int client,int pid){
   int count;
   if(pid<1||server<1||server>65535||client<1||client>65535||!Count(table,24,out count))return false;
   int matches=0;
   for(int i=0;i<count;i++){
    int n=4+i*24;
    if(Word(table,n)==Established&&Word(table,n+4)==0x0100007f&&Word(table,n+12)==0x0100007f&&
       Port(table,n+8)==server&&Port(table,n+16)==client){
     if(Word(table,n+20)!=pid)return false;matches++;
    }
   }
   return matches==1;
  }
  // IPv4 MIB_TCPROW_OWNER_PID=24 bytes; IPv6 MIB_TCP6ROW_OWNER_PID=56.
  internal static bool ListenerRows(byte[] v4,byte[] v6,int port,int pid){
   int a,b;
   if(port<1||port>65535||pid<0||!Count(v4,24,out a)||!Count(v6,56,out b))return false;
   // An IPv6 listener on the port could include wildcard dual-stack; reject
   // all IPv6 listeners on this one port, even otherwise valid same-owner.
   for(int i=0;i<b;i++){int n=4+i*56;if(Word(v6,n+48)==Listen&&Port(v6,n+20)==port)return false;}
   int matches=0;
   for(int i=0;i<a;i++){
    int n=4+i*24;
    if(Word(v4,n)!=Listen||Port(v4,n+8)!=port)continue;
    if(pid==0||Word(v4,n+4)!=0x0100007f||Word(v4,n+20)!=pid)return false;matches++;
   }
   return matches==(pid==0?0:1);
  }
  static bool Count(byte[] buffer,int stride,out int count){
   count=0;if(buffer==null||buffer.Length<4||buffer.Length>Limit)return false;
   count=Word(buffer,0);return count>=0&&count<=(buffer.Length-4)/stride;
  }
  internal static byte[] Snapshot(int family){
   int size=0;uint status=GetExtendedTcpTable(IntPtr.Zero,ref size,false,family,5,0);
   if((status!=122&&status!=0)||size<4||size>Limit)return null;
   // No sockets opened: only snapshot the Windows in-kernel tables.
   var memory=Marshal.AllocHGlobal(size);
   try{
    int available=size;
    if(GetExtendedTcpTable(memory,ref size,false,family,5,0)!=0||size<4||size>available)return null;
    var table=new byte[size];Marshal.Copy(memory,table,0,size);return table;
   }finally{Marshal.FreeHGlobal(memory);}
  }
  static int Port(byte[] b,int at){return b[at]*256+b[at+1];}
  static int Word(byte[] b,int at){return BitConverter.ToInt32(b,at);}
  [DllImport("iphlpapi.dll")] static extern uint GetExtendedTcpTable(IntPtr table,ref int length,bool sort,int family,int tableClass,uint reserved);
 }
}
