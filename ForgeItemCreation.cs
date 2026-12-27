using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Web.Script.Serialization;

// Item creation is isolated from byte patches: the game owns allocation,
// inventory registration, and copying the temporary enchantment candidates.
public static class ForgeItemCreation {
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern IntPtr LoadLibrary(string path);
    [DllImport("kernel32.dll",CharSet=CharSet.Ansi,SetLastError=true)] static extern IntPtr GetProcAddress(IntPtr module,string name);
    [DllImport("kernel32.dll")] static extern bool FreeLibrary(IntPtr module);
    [DllImport("kernel32.dll")] static extern ulong GetTickCount64();
    [DllImport("user32.dll",SetLastError=true)] static extern IntPtr SetWindowsHookEx(int type,IntPtr callback,IntPtr module,uint thread);
    [DllImport("user32.dll",SetLastError=true)] static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll",SetLastError=true)] static extern uint GetWindowThreadProcessId(IntPtr window,out uint process);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll",SetLastError=true)] static extern bool PostThreadMessage(uint thread,uint message,UIntPtr wp,IntPtr lp);
    private static readonly byte[] EventCode={0x40,0x55,0x56,0x57,0x41,0x54,0x41,0x55,0x41,0x56,0x41,0x57,0x48,0x81,0xEC,0xF0,0,0,0};
    private const int RequestSize=280;
    private static string Encode(bool success,string message,bool attempted,int count) {
        return new JavaScriptSerializer().Serialize(new{success=success,message=message,writeAttempted=attempted,partial=attempted&&!success,appliedCount=count});
    }
    internal static float RawPower(int power) {
        if(power<1||power>263)throw new InvalidOperationException("Item-Stärke muss zwischen 1 und 263 liegen.");
        return (power+9)/10.0f+0.00001f;
    }
    internal static byte[] BuildRequest(ForgeContext c,ForgePlan p,long[] functions,bool inspect) {
        var a=(Dictionary<string,object>)c.Data["anchors"];
        byte[] bytes=new byte[RequestSize];
        using(var stream=new MemoryStream(bytes))using(var w=new BinaryWriter(stream)) {
            w.Write(0x45464935u);w.Write(1);w.Write(0);w.Write(0);w.Write(GetTickCount64()+8000);
            w.Write(c.ModuleBase);
            foreach(string k in new[]{"world","instance","local","controller","pawn","stash"})w.Write(Convert.ToInt64(a[k]));
            foreach(long f in functions)w.Write(f);
            w.Write(inspect?0:p.NewItemTypeId);w.Write(inspect?0:p.Power);w.Write(inspect?0:p.Rarity);w.Write(0);
            w.Write(0);w.Write(0);w.Write(0);w.Write(0);
            if(!inspect)w.Write(ForgeReader.NewItemEnchantments(p.NewItemTypeId));
        }
        return bytes;
    }
    private static void ValidatePlan(ForgeContext c,string session,ForgePlan[] plans) {
        if(String.IsNullOrEmpty(session)||session!=c.Session)throw new InvalidOperationException("Charakter oder Szene hat gewechselt. Bitte neu vormerken.");
        if(plans==null||plans.Length!=1||plans[0]==null||plans[0].Kind!="createItem")
            throw new InvalidOperationException("Neue Items bitte einzeln und getrennt von anderen Aktionen anwenden.");
        var p=plans[0];RawPower(p.Power);
        string technical=ForgeReader.NewItemTechnicalName(p.NewItemTypeId,p.Rarity);
        if(c.Memory.Name(c.ModuleBase,p.NewItemTypeId)!=technical)throw new InvalidOperationException("Die Item-Identität stimmt nicht mit der Spielversion überein.");
        if(c.Data.ContainsKey("equipmentError"))throw new InvalidOperationException("Ausrüstung ist nicht vollständig lesbar. Keine Item-Erstellung.");
        string bridge=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"EmeraldForge.ItemBridge.dll");
        if(!File.Exists(bridge))throw new InvalidOperationException("Die native Item-Erweiterung fehlt neben der EXE.");
        if(!c.Memory.Bytes(c.ModuleBase+0x1244C30,EventCode.Length).SequenceEqual(EventCode))throw new InvalidOperationException("Der Spielaufruf entspricht nicht der geprüften Version.");
    }
    internal static long[] FindFunctions(ForgeContext c) {
        var m=c.Memory;var a=(Dictionary<string,object>)c.Data["anchors"];long stash=Convert.ToInt64(a["stash"]);
        var classes=new HashSet<long>();long cl=m.Ptr(stash+16);
        for(int depth=0;depth<10&&cl!=0;depth++){if(!classes.Add(cl))throw new InvalidOperationException("Ungültige Klassenhierarchie.");cl=m.Ptr(cl+64);}
        string[] names={"ClientAddItem","GetMaxInventoryCount","GetNumItemsInStorageChest"};long[] result=new long[3];
        long registry=c.ModuleBase+0x46556C8,chunks=m.RequiredPointer(registry,"objects");int n=m.Int(registry+20),nc=m.Int(registry+28);
        if(n<1||n>2000000||nc<1||nc>64||n>nc*65536)throw new InvalidOperationException("Objektliste ist nicht unterstützt.");
        long chunk=0;
        for(int i=0;i<n;i++) {
            if(i%65536==0)chunk=m.RequiredPointer(chunks+(i/65536)*8,"objectChunk");
            long obj=m.Ptr(chunk+(i%65536)*24);if(obj==0)continue;
            byte[] header=m.Bytes(obj,40);if(!classes.Contains(BitConverter.ToInt64(header,32)))continue;
            string name=m.Name(c.ModuleBase,BitConverter.ToInt32(header,24));int index=Array.IndexOf(names,name);if(index<0)continue;
            if(result[index]!=0)throw new InvalidOperationException("Spielaufruf ist nicht eindeutig.");
            long fc=BitConverter.ToInt64(header,16);
            if(m.Name(c.ModuleBase,m.Int(fc+24))!="Function"||BitConverter.ToUInt16(m.Bytes(obj+0x9E,2),0)!=(index==0?120:4))
                throw new InvalidOperationException("Parameter des Spielaufrufs sind nicht bestätigt.");
            result[index]=obj;
        }
        if(result.Any(f=>f==0))throw new InvalidOperationException("Benötigter Spielaufruf nicht gefunden.");
        return result;
    }
    public static string PreviewJson(string session,ForgePlan[] plans) {
        try {using(var c=ForgeContext.Open()){ValidatePlan(c,session,plans);return Encode(true,"Neues Item vorgemerkt. Inventarlimit und Sicherung werden beim Anwenden geprüft.",false,0);}}
        catch(Exception e){return Encode(false,e.Message,false,0);}
    }
    // Opaque copies only: save data is never decoded, decrypted or modified.
    internal static string BackupSaves(string destination,IEnumerable<string> roots) {
        // LocalAppData/Dungeons also contains a live Chromium log/cache tree.
        // Back up actual profile directories, never the application's runtime data.
        var found=roots.Where(Directory.Exists).SelectMany(path=>FindSaveProfiles(new DirectoryInfo(path),0))
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(path=>path,StringComparer.OrdinalIgnoreCase).ToArray();
        if(found.Length==0)throw new InvalidOperationException("Kein Spielstand für die Sicherung gefunden. Nichts angelegt.");
        string folder=Path.Combine(destination,DateTime.UtcNow.ToString("yyyyMMdd-HHmmssfff",CultureInfo.InvariantCulture)+"-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);int files=0,characters=0;var manifest=new List<object>();
        for(int i=0;i<found.Length;i++)CopyDirectory(new DirectoryInfo(found[i]),Path.Combine(folder,"root-"+i),found[i],manifest,ref files,ref characters);
        if(files==0||characters==0)throw new InvalidOperationException("Keine vollständige Charaktersicherung gefunden. Nichts angelegt.");
        File.WriteAllText(Path.Combine(folder,"manifest.json"),new JavaScriptSerializer().Serialize(new{at=DateTime.UtcNow.ToString("o"),roots=found,files=manifest}));
        return folder;
    }
    private static bool IsRuntimeDirectory(string name) {
        return new[]{"Logs","Crashes","Cache","Caches","WebCache","GPUCache","Code Cache","Temp"}
            .Any(value=>name.Equals(value,StringComparison.OrdinalIgnoreCase)) || name.StartsWith("webcache_",StringComparison.OrdinalIgnoreCase);
    }
    private static IEnumerable<string> FindSaveProfiles(DirectoryInfo directory,int depth) {
        if(depth>8||IsRuntimeDirectory(directory.Name)||(directory.Attributes&FileAttributes.ReparsePoint)!=0)yield break;
        var children=directory.GetDirectories();
        if(children.Any(child=>child.Name.Equals("Characters",StringComparison.OrdinalIgnoreCase))) {
            yield return directory.FullName;yield break;
        }
        foreach(var child in children)foreach(string profile in FindSaveProfiles(child,depth+1))yield return profile;
    }
    private static void CopyDirectory(DirectoryInfo source,string target,string root,List<object> manifest,ref int files,ref int characters) {
        if((source.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidOperationException("Verknüpfter Spielstandordner wird nicht automatisch gesichert.");
        Directory.CreateDirectory(target);
        foreach(var file in source.GetFiles()) {
            if(file.Extension.Equals(".log",StringComparison.OrdinalIgnoreCase))continue;
            if((file.Attributes&FileAttributes.ReparsePoint)!=0||file.Length>50000000)throw new InvalidOperationException("Spielstanddatei ist nicht sicher kopierbar.");
            byte[] original=File.ReadAllBytes(file.FullName);string copy=Path.Combine(target,file.Name);File.WriteAllBytes(copy,original);
            if(!original.SequenceEqual(File.ReadAllBytes(file.FullName))||!original.SequenceEqual(File.ReadAllBytes(copy)))throw new InvalidOperationException("Spielstand änderte sich während der Sicherung. Bitte erneut vormerken.");
            string hash;using(var sha=SHA256.Create())hash=BitConverter.ToString(sha.ComputeHash(original)).Replace("-","");
            manifest.Add(new{source=file.FullName,backup=copy,sha256=hash});files++;
            if(file.Extension.Equals(".dat",StringComparison.OrdinalIgnoreCase)&&file.Directory.Name.Equals("Characters",StringComparison.OrdinalIgnoreCase))characters++;
        }
        foreach(var child in source.GetDirectories())if(!IsRuntimeDirectory(child.Name))CopyDirectory(child,Path.Combine(target,child.Name),root,manifest,ref files,ref characters);
    }
    private static IEnumerable<string> SaveRoots() {
        string profile=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return new[]{Path.Combine(profile,"Saved Games","Mojang Studios","Dungeons"),Path.Combine(local,"Dungeons"),Path.Combine(local,"Packages","Microsoft.Lovika_8wekyb3d8bbwe","LocalCache","Local","Dungeons")};
    }
    private static byte[] Send(ForgeContext c,byte[] bytes) {
        string dll=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"EmeraldForge.ItemBridge.dll");
        uint pid;uint thread=GetWindowThreadProcessId(c.Game.MainWindowHandle,out pid);
        if(thread==0||pid!=(uint)c.Game.Id)throw new InvalidOperationException("Das Spielfenster ist nicht erreichbar.");
        IntPtr module=LoadLibrary(dll);if(module==IntPtr.Zero)throw new Win32Exception(Marshal.GetLastWin32Error(),"Item-Erweiterung kann nicht geladen werden.");
        IntPtr hook=IntPtr.Zero;
        try {
            IntPtr callback=GetProcAddress(module,"ForgeItemHook");if(callback==IntPtr.Zero)throw new InvalidOperationException("Item-Erweiterung hat eine falsche Version.");
            byte[] random=new byte[8];using(var rng=RandomNumberGenerator.Create())rng.GetBytes(random);ulong token=BitConverter.ToUInt64(random,0);
            string name="Local\\EmeraldForge.Item."+c.Game.Id+"."+token.ToString("X16");
            using(var mapping=MemoryMappedFile.CreateNew(name,RequestSize))using(var view=mapping.CreateViewAccessor()) {
                view.WriteArray(0,bytes,0,bytes.Length);view.Flush();
                hook=SetWindowsHookEx(3,callback,module,thread);if(hook==IntPtr.Zero)throw new Win32Exception(Marshal.GetLastWin32Error(),"Spielthread ist nicht erreichbar.");
                if(!PostThreadMessage(thread,RegisterWindowMessage("EmeraldForge.ItemCreation.v1"),new UIntPtr(token),IntPtr.Zero))throw new Win32Exception(Marshal.GetLastWin32Error());
                var clock=Stopwatch.StartNew();
                while(clock.ElapsedMilliseconds<10000) {
                    int state=view.ReadInt32(8);if(state==2){view.ReadArray(0,bytes,0,bytes.Length);return bytes;}
                    Thread.Sleep(20);
                }
                // Cancel only a not-yet-started request atomically in the shared view.
                unsafe {byte* pointer=null;view.SafeMemoryMappedViewHandle.AcquirePointer(ref pointer);try {Interlocked.CompareExchange(ref *(int*)(pointer+8),-1,0);}finally{view.SafeMemoryMappedViewHandle.ReleasePointer();}}
                view.ReadArray(0,bytes,0,bytes.Length);
                // An in-flight function can still complete; never repeat after timeout.
                if(BitConverter.ToInt32(bytes,8)==1)bytes[116]=1;
                return bytes;
            }
        } finally {if(hook!=IntPtr.Zero)UnhookWindowsHookEx(hook);FreeLibrary(module);}
    }
    public static string ApplyJson(string session,ForgePlan[] plans) {
        bool attempted=false;string history=null;
        try {using(var c=ForgeContext.Open()) {
            ValidatePlan(c,session,plans);long[] functions=FindFunctions(c);
            string backup=BackupSaves(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"backups","before-item-creation"),SaveRoots());
            // Reopen after backup and object lookup; a scene switch invalidates this exact request.
            using(var current=ForgeContext.Open()) {
                ValidatePlan(current,session,plans);
                string logs=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"apply-history");Directory.CreateDirectory(logs);
                history=Path.Combine(logs,"item-"+Guid.NewGuid().ToString("N")+".jsonl");
                File.WriteAllText(history,new JavaScriptSerializer().Serialize(new{status="prepared",backup=backup,typeId=plans[0].NewItemTypeId,power=plans[0].Power,rarity=plans[0].Rarity}));
                attempted=true;
                byte[] result=Send(current,BuildRequest(current,plans[0],functions,false));
                attempted=BitConverter.ToInt32(result,116)!=0;int state=BitConverter.ToInt32(result,8),code=BitConverter.ToInt32(result,12);
                bool ok=state==2&&code==1;
                string message=ok?"Neues Item angelegt; Stärke und Erhalt vorhandener Items geprüft. Sicherung: "+backup:
                    state!=2?"Zeitüberschreitung. Ausgang unbekannt; nicht erneut anwenden.":code==-5?"Inventar und Truhe haben keinen bestätigten freien Platz. Nichts angelegt.":"Item-Erstellung abgebrochen (Code "+code+"). "+(attempted?"Ausgang prüfen; nicht wiederholen.":"Nichts angelegt.");
                string encoded=Encode(ok,message,attempted,ok?1:0);File.AppendAllText(history,"\n"+encoded);return encoded;
            }
        }}catch(Exception e){return Encode(false,e.Message,attempted,0);}
    }
    // Explicit, read-only integration probe. Never invoked by timers or normal Preview.
    public static string InspectJson() {
        try {using(var c=ForgeContext.Open()) {
            var result=Send(c,BuildRequest(c,new ForgePlan(),FindFunctions(c),true));
            return new JavaScriptSerializer().Serialize(new{state=BitConverter.ToInt32(result,8),code=BitConverter.ToInt32(result,12),attempted=BitConverter.ToInt32(result,116),count=BitConverter.ToInt32(result,120),storage=BitConverter.ToInt32(result,128),maximum=BitConverter.ToInt32(result,132)});
        }}catch(Exception e){return Encode(false,e.Message,false,0);}
    }
}
