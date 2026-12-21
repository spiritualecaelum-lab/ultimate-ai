using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

internal sealed class PartnerFrameSample {
 internal readonly int Width,Height;
 internal readonly byte[] Pixels,Jpeg;
 PartnerFrameSample(int width,int height,byte[] pixels,byte[] jpg){Width=width;Height=height;Pixels=pixels;Jpeg=jpg;}
 [DllImport("msvcrt.dll",CallingConvention=CallingConvention.Cdecl,EntryPoint="memcmp",ExactSpelling=true)]
 static extern int CompareMemory(IntPtr first,IntPtr second,UIntPtr bytes);
 static bool Same(BitmapData data,int rowLength,PartnerFrameSample previous) {
  GCHandle pinned=GCHandle.Alloc(previous.Pixels,GCHandleType.Pinned);
  try{
   var start=pinned.AddrOfPinnedObject();
   if(data.Stride==rowLength)return CompareMemory(data.Scan0,start,(UIntPtr)previous.Pixels.Length)==0;
   for(int y=0;y<previous.Height;y++)
    if(CompareMemory(IntPtr.Add(data.Scan0,y*data.Stride),IntPtr.Add(start,y*rowLength),(UIntPtr)rowLength)!=0)return false;
   return true;
  }finally{pinned.Free();}
 }
 internal static PartnerFrameSample Prepare(Bitmap scaled,PartnerFrameSample previous){
  // Keeps only the current screen in memory for an opt-in session; nothing here writes to disk.
  var rect=new Rectangle(0,0,scaled.Width,scaled.Height);
  var bits=scaled.LockBits(rect,ImageLockMode.ReadOnly,PixelFormat.Format24bppRgb);
  byte[] pixels;
  try {
   int rowLength=scaled.Width*3;
   if(previous!=null&&previous.Width==scaled.Width&&previous.Height==scaled.Height&&Same(bits,rowLength,previous))return null;
   pixels=new byte[rowLength*scaled.Height];
   if(bits.Stride==rowLength)Marshal.Copy(bits.Scan0,pixels,0,pixels.Length);
   else for(int y=0;y<scaled.Height;y++)Marshal.Copy(IntPtr.Add(bits.Scan0,y*bits.Stride),pixels,y*rowLength,rowLength);
  } finally {scaled.UnlockBits(bits);}
  using(var ms=new MemoryStream()){scaled.Save(ms,ImageFormat.Jpeg);return new PartnerFrameSample(scaled.Width,scaled.Height,pixels,ms.ToArray());}
 }
}
