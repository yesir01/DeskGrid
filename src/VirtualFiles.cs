using System;
using System.IO;
using System.Text;
using System.Windows;
using System.Runtime.InteropServices;
using Com=System.Runtime.InteropServices.ComTypes;

namespace DeskGrid {
static class VirtualFiles {
    [DllImport("ole32.dll")]static extern void ReleaseStgMedium(ref Com.STGMEDIUM medium);
    [DllImport("kernel32.dll")]static extern IntPtr GlobalLock(IntPtr handle);
    [DllImport("kernel32.dll")]static extern bool GlobalUnlock(IntPtr handle);
    [DllImport("kernel32.dll")]static extern UIntPtr GlobalSize(IntPtr handle);
    static Com.STGMEDIUM Get(Com.IDataObject source,string name,int index,Com.TYMED type){
        var fmt=new Com.FORMATETC{cfFormat=unchecked((short)DataFormats.GetDataFormat(name).Id),
            dwAspect=Com.DVASPECT.DVASPECT_CONTENT,lindex=index,tymed=type};
        Com.STGMEDIUM medium;
        source.GetData(ref fmt,out medium);
        return medium;
    }
    static IOException Invalid(){return new IOException("拖放数据不完整或格式无效。请先解压到文件夹，再拖入桌格。");}
    static void Bytes(IntPtr handle,Action<IntPtr,long> read){
        long length=checked((long)GlobalSize(handle).ToUInt64());
        if(length==0){read(IntPtr.Zero,0);return;}
        IntPtr address=GlobalLock(handle);
        if(address==IntPtr.Zero)throw Invalid();
        try{read(address,length);}finally{GlobalUnlock(handle);}
    }
    static void Content(Com.IDataObject source,int index,Archives.Output output,string name,long length){
        Com.STGMEDIUM medium;
        try{medium=Get(source,"FileContents",index,Com.TYMED.TYMED_ISTREAM|Com.TYMED.TYMED_HGLOBAL);}
        catch(COMException){medium=Get(source,"FileContents",index,Com.TYMED.TYMED_HGLOBAL);}
        long total=0;
        try{
            var buffer=output.Buffer;
            if(medium.tymed==Com.TYMED.TYMED_ISTREAM){
                var stream=(Com.IStream)Marshal.GetObjectForIUnknown(medium.unionmember);
                var count=Marshal.AllocHGlobal(4);
                try{
                    output.Write(name,false,delegate{
                        Marshal.WriteInt32(count,0);
                        stream.Read(buffer,buffer.Length,count);
                        int n=Marshal.ReadInt32(count);
                        if(n<0||n>buffer.Length)throw Invalid();
                        total+=n;return n;
                    });
                }finally{Marshal.FreeHGlobal(count);if(Marshal.IsComObject(stream))Marshal.ReleaseComObject(stream);}
            }else if(medium.tymed==Com.TYMED.TYMED_HGLOBAL){
                Bytes(medium.unionmember,delegate(IntPtr ptr,long size){
                    if(length>=0&&length>size)throw Invalid();
                    long end=length>=0?length:size;
                    output.Write(name,false,delegate{
                        int n=(int)Math.Min(buffer.Length,end-total);
                        if(n>0)Marshal.Copy(new IntPtr(ptr.ToInt64()+total),buffer,0,n);
                        total+=n;return n;
                    });
                });
            }else throw Invalid();
            if(length>=0&&length!=total)throw Invalid();
        }finally{ReleaseStgMedium(ref medium);}
    }
    // FILEGROUPDESCRIPTOR holds fixed-size FILEDESCRIPTORW/A entries. Each
    // FileContents request uses the original index, including directory slots.
    internal static void Extract(Com.IDataObject data,string stage,bool wide){
        var medium=Get(data,wide?"FileGroupDescriptorW":"FileGroupDescriptor",-1,Com.TYMED.TYMED_HGLOBAL);
        byte[] header=null;
        try{
            if(medium.tymed!=Com.TYMED.TYMED_HGLOBAL)throw Invalid();
            Bytes(medium.unionmember,delegate(IntPtr ptr,long size){
                if(size<4)throw Invalid();
                int n=Marshal.ReadInt32(ptr);
                if(n<1||n>50000)throw Invalid();
                int need=4+n*(wide?592:332);
                if(size<need)throw Invalid();
                header=new byte[need];Marshal.Copy(ptr,header,0,need);
            });
        }finally{ReleaseStgMedium(ref medium);}
        var output=new Archives.Output(stage,null);
        int stride=wide?592:332;
        for(int at=4,index=0;at<header.Length;at+=stride,index++){
            int flags=BitConverter.ToInt32(header,at);
            int attr=BitConverter.ToInt32(header,at+36);
            string raw=(wide?Encoding.Unicode:Encoding.Default).GetString(header,at+72,stride-72);
            int end=raw.IndexOf((char)0);if(end<=0)throw Invalid();
            string name=raw.Substring(0,end);
            if((flags&4)!=0&&(attr&0x400)!=0)throw Invalid();
            if((flags&4)!=0&&(attr&16)!=0){output.Write(name,true,null);continue;}
            long size=(flags&64)==0?-1:checked((long)BitConverter.ToUInt32(header,at+64)*4294967296L+BitConverter.ToUInt32(header,at+68));
            if(size>8L*1024*1024*1024)throw Invalid();
            Content(data,index,output,name,size);
        }
    }
}
}
