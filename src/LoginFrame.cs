using System;
using System.IO;

namespace DeskGrid {
// Legacy login-view.bin bitmap caches are retired in 2.3.0 in favor of direct
// lightweight layout rendering plus durable icon-preference preservation.
static class LoginFrame {
    internal static string Cache{get{return Path.Combine(Store.Home,"login-view.bin");}}
    internal static void Forget(){
        if(Program.Test)return;
        try{if(File.Exists(Cache))File.Delete(Cache);}catch(Exception ex){Program.Log(ex);}
    }
    internal static void Close(){}
}
}
