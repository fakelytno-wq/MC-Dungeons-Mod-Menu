using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

public sealed class ForgePlan {
    public string Kind,Label,ItemToken;
    public long Amount;
    public int EnchantmentTypeId,Level,Group;
    public int NewItemTypeId,Power,Rarity;
}

internal static class ForgeIdentity {
    internal static string SessionToken(int processId,long started,Dictionary<string,object> data) {
        var a=(Dictionary<string,object>)data["anchors"];
        object profile;data.TryGetValue("currencyProfile",out profile);
        return processId+":"+started+":"+Convert.ToInt64(a["world"]).ToString("X")+":"+Convert.ToInt64(a["pawn"]).ToString("X")+
            ":"+Convert.ToInt64(a["stash"]).ToString("X")+":"+Convert.ToInt64(a["wallet"]).ToString("X")+":"+Convert.ToInt64(profile).ToString("X");
    }
    internal static string ItemToken(string session,Dictionary<string,object> item) {
        object address,count,bytes;
        item.TryGetValue("enchantmentAddress",out address);item.TryGetValue("enchantmentCount",out count);item.TryGetValue("enchantmentBytes",out bytes);
        return session+"/"+Convert.ToInt64(item["itemAddress"]).ToString("X")+"/"+item["slot"]+"/"+item["serializedId"]+"/"+
            Convert.ToBase64String(BitConverter.GetBytes(Convert.ToSingle(item["powerRaw"])))+"/"+item["rarity"]+"/"+address+"/"+count+"/"+bytes;
    }
}

internal sealed class ForgeContext : IDisposable {
    internal Process Game;
    internal ForgeMemory Memory;
    internal long ModuleBase,StartFileTime;
    internal int ModuleSize;
    internal Dictionary<string,object> Data;
    internal string Session;
    internal static ForgeContext Open() {
        var context=new ForgeContext();
        try {
            Process[] games=Process.GetProcessesByName("Dungeons");
            if(games.Length!=1){foreach(var game in games)game.Dispose();throw new InvalidOperationException("Genau ein laufender Dungeons-Prozess wird benötigt.");}
            context.Game=games[0];var module=context.Game.MainModule;
            Match match=Regex.Match(module.FileName,@"Microsoft\.Lovika_([0-9.]+)_",RegexOptions.IgnoreCase);
            if(!match.Success||match.Groups[1].Value!="1.17.0.0")throw new InvalidOperationException("Die geprüfte Store-Version 1.17.0.0 ist nicht aktiv.");
            context.ModuleBase=module.BaseAddress.ToInt64();context.ModuleSize=module.ModuleMemorySize;
            DateTime started=context.Game.StartTime.ToUniversalTime();context.StartFileTime=started.ToFileTimeUtc();
            context.Memory=new ForgeMemory(context.Game.Id);
            context.Data=context.Memory.Snapshot(context.ModuleBase,context.ModuleSize);
            context.Session=ForgeIdentity.SessionToken(context.Game.Id,started.Ticks,context.Data);
            return context;
        }catch{context.Dispose();throw;}
    }
    public void Dispose(){if(Memory!=null)Memory.Dispose();if(Game!=null)Game.Dispose();}
}

internal sealed class ForgePatch {
    internal long Address;
    internal byte[] Before,After;
    internal string Label;
    internal int SourcePlans=1,CurrencyType;
    internal Dictionary<string,object> Item;
}
internal sealed class ForgeBatch {
    internal readonly List<ForgePatch> Patches=new List<ForgePatch>();
    internal int PlanCount;
}
internal interface IForgePatchSink {
    void Guard(ForgePatch patch);
    byte[] Read(long address,int length);
    void Write(long address,byte[] bytes);
}
internal sealed class ForgeCommitResult {
    internal bool Success,Partial,WriteAttempted;
    internal int AppliedCount;
    internal string Message;
}

internal static class ForgeCommitter {
    internal static bool Equal(byte[] a,byte[] b) {return a!=null&&b!=null&&a.SequenceEqual(b);}
    internal static ForgeCommitResult Execute(ForgeBatch batch,IForgePatchSink sink) {
        var result=new ForgeCommitResult();
        try {
            if(batch==null||sink==null||batch.Patches.Count<1||batch.Patches.Count>100)
                throw new InvalidOperationException("Leerer oder zu großer Änderungssatz.");
            var ranges=new List<Tuple<long,long>>();
            foreach(var patch in batch.Patches) {
                if(patch==null||patch.Before==null||patch.After==null||patch.Before.Length!=patch.After.Length||patch.Before.Length<1||patch.Before.Length>144||patch.Address<0)
                    throw new InvalidOperationException("Ungültiger Änderungssatz.");
                ranges.Add(Tuple.Create(patch.Address,checked(patch.Address+patch.Before.Length)));
            }
            var ordered=ranges.OrderBy(range=>range.Item1).ToArray();
            for(int i=1;i<ordered.Length;i++)if(ordered[i].Item1<ordered[i-1].Item2)
                throw new InvalidOperationException("Überlappende Änderungsziele; nichts geschrieben.");
            // Validate every pending write before the first write; no retries.
            foreach(var patch in batch.Patches) {
                if(patch.Before==null||patch.After==null||patch.Before.Length!=patch.After.Length||patch.Before.Length<1||patch.Before.Length>144)
                    throw new InvalidOperationException("Ungültiger Änderungssatz.");
                sink.Guard(patch);
                if(!Equal(sink.Read(patch.Address,patch.Before.Length),patch.Before))throw new InvalidOperationException("Werte haben sich geändert. Bitte neu vormerken.");
            }
            foreach(var patch in batch.Patches) {
                sink.Guard(patch);
                if(!Equal(sink.Read(patch.Address,patch.Before.Length),patch.Before))throw new InvalidOperationException("Werte wurden inzwischen verändert. Keine automatische Wiederholung.");
                result.WriteAttempted=true;
                sink.Write(patch.Address,patch.After);
                if(!Equal(sink.Read(patch.Address,patch.After.Length),patch.After))throw new InvalidOperationException("Schreibprüfung fehlgeschlagen; aktuellen Zustand erneut lesen.");
                result.AppliedCount+=patch.SourcePlans;
            }
            result.Success=true;
            result.Message=result.AppliedCount+" Aktionen geschrieben und unmittelbar zurückgelesen. Verzauberungen können erneutes Aus-/Anlegen erfordern. Das Spiel kann Änderungen speichern.";
        }catch(Exception e) {
            result.Partial=result.WriteAttempted;
            result.Message=(result.Partial?"Abgebrochen nach Schreibversuch. "+result.AppliedCount+" Aktionen bestätigt. ":"Nichts geschrieben. ")+e.Message;
        }
        return result;
    }
}

// Opened lazily by the manual Apply path only, never by Preview or polling.
internal sealed class ForgeLiveSink : IForgePatchSink,IDisposable {
    [DllImport("kernel32.dll",SetLastError=true)]
    private static extern IntPtr OpenProcess(uint rights,bool inherit,uint processId);
    [DllImport("kernel32.dll",SetLastError=true)]
    [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool WriteProcessMemory(IntPtr process,IntPtr address,byte[] buffer,UIntPtr size,out UIntPtr written);
    [DllImport("kernel32.dll",SetLastError=true)]
    [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetProcessTimes(IntPtr process,out long creation,out long exit,out long kernel,out long user);
    [DllImport("kernel32.dll",SetLastError=true)]
    [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);
    private readonly ForgeContext context;
    private IntPtr writer;
    internal ForgeLiveSink(ForgeContext current){context=current;}
    public byte[] Read(long address,int length){return context.Memory.Bytes(address,length);}
    public void Guard(ForgePatch patch) {
        var a=(Dictionary<string,object>)context.Data["anchors"];var memory=context.Memory;
        long world=Convert.ToInt64(a["world"]),pawn=Convert.ToInt64(a["pawn"]),stash=Convert.ToInt64(a["stash"]),wallet=Convert.ToInt64(a["wallet"]);
        if(context.Game.HasExited||memory.Ptr(context.ModuleBase+0x47540B0)!=world||
            memory.Ptr(world+0x160)!=Convert.ToInt64(a["instance"])||
            memory.Ptr(Convert.ToInt64(a["local"])+0x30)!=Convert.ToInt64(a["controller"])||
            memory.Ptr(Convert.ToInt64(a["controller"])+0x360)!=pawn||memory.Ptr(pawn+0xEC0)!=stash||memory.Ptr(pawn+0xE78)!=wallet)
            throw new InvalidOperationException("Charakter oder Szene hat gewechselt. Bitte neu vormerken.");
        object[] players=memory.ArrayHeader(Convert.ToInt64(a["instance"])+0x38,4);
        if((int)players[1]!=1||memory.Ptr((long)players[0])!=Convert.ToInt64(a["local"]))
            throw new InvalidOperationException("Der aktive lokale Spieler hat gewechselt.");
        object profileIdentity;
        if(context.Data.TryGetValue("currencyProfile",out profileIdentity)) {
            long owner=memory.RequiredPointer(wallet+0xE8,"walletOwner");
            long account=memory.RequiredPointer(owner+0xEE0,"currencyAccount");
            if(memory.Ptr(account+0x100)!=Convert.ToInt64(profileIdentity))throw new InvalidOperationException("Das Charakterprofil hat gewechselt.");
        }
        if(patch.Item!=null) {
            var item=patch.Item;long expected=Convert.ToInt64(item["itemAddress"]),current=0;
            int slot=Convert.ToInt32(item["slot"]);
            if((string)item["location"]=="equipped") {
                object[] map=memory.ArrayHeader(stash+0x320,64);int key=Convert.ToInt32(item["equipmentKey"]);
                if((int)map[1]>16)throw new InvalidOperationException("Ausrüstungsstruktur wurde geändert.");
                for(int i=0;i<(int)map[1];i++)if(memory.Byte((long)map[0]+i*24)==key) {
                    long slotAddress=memory.RequiredPointer((long)map[0]+i*24+8,"equipmentSlot");
                    if(current!=0)throw new InvalidOperationException("Ausrüstungsplatz nicht eindeutig.");
                    current=memory.Ptr(slotAddress+0x30);
                }
            } else {
                object[] inventory=memory.ArrayHeader(stash+0x300,4096);
                if(slot<0||slot>=(int)inventory[1])throw new InvalidOperationException("Inventarplatz nicht mehr vorhanden.");
                long slotAddress=memory.RequiredPointer((long)inventory[0]+slot*8,"inventorySlot");current=memory.Ptr(slotAddress+0x30);
            }
            if(current!=expected||memory.Int(expected+0x28+0xC)!=Convert.ToInt32(item["serializedId"])||
                memory.Byte(expected+0x28+0x38)!=Convert.ToInt32(item["rarity"])||
                !BitConverter.GetBytes(memory.Float(expected+0x28+0x14)).SequenceEqual(BitConverter.GetBytes(Convert.ToSingle(item["powerRaw"]))))
                throw new InvalidOperationException("Das Zielitem wurde verschoben oder verändert.");
            object[] enchants=memory.ArrayHeader(expected+0x28+0x18,64);
            if((long)enchants[0]!=Convert.ToInt64(item["enchantmentAddress"])||(int)enchants[1]!=9)
                throw new InvalidOperationException("Verzauberungsspeicher wurde geändert.");
        } else {
            long owner=memory.RequiredPointer(wallet+0xE8,"walletOwner");
            long account=memory.RequiredPointer(owner+0xEE0,"currencyAccount");
            long profile=memory.RequiredPointer(account+0x100,"currencyProfile");
            long begin=memory.Ptr(profile+0xF8),end=memory.Ptr(profile+0x100),entry=patch.Address-8;
            if(!ForgeMemory.IsPointer(begin)||end<begin||(end-begin)%12!=0||(end-begin)/12>64||entry<begin||entry>=end||(entry-begin)%12!=0||
                memory.Int(entry)!=patch.CurrencyType||memory.Int(entry+4)!=0)
                throw new InvalidOperationException("Währungseintrag wurde geändert.");
        }
    }
    public void Write(long address,byte[] bytes) {
        if(writer==IntPtr.Zero) {
            writer=OpenProcess(0x1038,false,(uint)context.Game.Id);
            if(writer==IntPtr.Zero)throw new Win32Exception(Marshal.GetLastWin32Error(),"Windows erlaubt keinen Schreibzugriff auf Dungeons.");
            long creation,exit,kernel,user;
            if(!GetProcessTimes(writer,out creation,out exit,out kernel,out user)||creation!=context.StartFileTime)
                throw new InvalidOperationException("Prozessidentität hat sich geändert. Nichts erneut versuchen.");
        }
        UIntPtr written;
        if(!WriteProcessMemory(writer,new IntPtr(address),bytes,new UIntPtr((uint)bytes.Length),out written)||written.ToUInt64()!=(ulong)bytes.Length)
            throw new Win32Exception(Marshal.GetLastWin32Error(),"Schreibzugriff nicht vollständig bestätigt.");
    }
    public void Dispose(){if(writer!=IntPtr.Zero){CloseHandle(writer);writer=IntPtr.Zero;}}
}

public static class ForgeActions {
    private static int applying;
    internal static byte[] EnchantmentGroup(byte[] before,int typeId,int level) {
        if(before==null||before.Length!=48||typeId<1||typeId>255||level<1||level>3)throw new InvalidOperationException("Ungültige Verzauberung oder Stufe.");
        byte[] after=(byte[])before.Clone();int chosen=-1,active=0;
        for(int i=0;i<3;i++) {
            int existingLevel=BitConverter.ToInt32(before,i*16+4);
            if(existingLevel<0||existingLevel>1000)throw new InvalidOperationException("Verzauberungsplatz nicht unterstützt.");
            if(existingLevel>0)active++;
            if(before[i*16]==typeId&&chosen<0)chosen=i;
        }
        if(active>1)throw new InvalidOperationException("Mehrere aktive Einträge im selben Platz; Bearbeitung gesperrt.");
        if(chosen<0)chosen=0;
        for(int i=0;i<3;i++)Array.Copy(BitConverter.GetBytes(i==chosen?level:0),0,after,i*16+4,4);
        after[chosen*16]=(byte)typeId;return after;
    }
    internal static int AddCurrency(int current,long amount) {
        if(current<0||amount<1||amount>1000000000||amount>(long)Int32.MaxValue-current)throw new InvalidOperationException("Betrag ungültig oder Bestand zu groß.");
        return checked(current+(int)amount);
    }
    private static ForgeBatch Prepare(ForgeContext context,string sessionToken,ForgePlan[] plans) {
        if(String.IsNullOrEmpty(sessionToken)||!String.Equals(sessionToken,context.Session,StringComparison.Ordinal))throw new InvalidOperationException("Charakter oder Szene hat gewechselt. Bitte neu vormerken.");
        if(plans==null||plans.Length<1||plans.Length>100)throw new InvalidOperationException("Bitte 1 bis 100 Aktionen vormerken.");
        var batch=new ForgeBatch{PlanCount=plans.Length};var groups=new HashSet<string>();
        var amounts=new Dictionary<string,long>();var currencyPlans=new Dictionary<string,int>();
        var inventory=(IEnumerable<Dictionary<string,object>>)context.Data["inventory"];
        foreach(var plan in plans) {
            if(plan==null)throw new InvalidOperationException("Leere Aktion.");
            if(plan.Kind=="emeralds"||plan.Kind=="gold") {
                if(plan.Amount<1||plan.Amount>1000000000)throw new InvalidOperationException("Betrag muss zwischen 1 und 1.000.000.000 liegen.");
                if(!amounts.ContainsKey(plan.Kind)){amounts[plan.Kind]=0;currencyPlans[plan.Kind]=0;}
                amounts[plan.Kind]=checked(amounts[plan.Kind]+plan.Amount);currencyPlans[plan.Kind]++;continue;
            }
            if(plan.Kind!="enchantment")throw new InvalidOperationException("Unbekannte Aktion.");
            if(plan.Group<1||plan.Group>3||plan.Level<1||plan.Level>3)throw new InvalidOperationException("Verzauberungsplatz und Stufe müssen zwischen 1 und 3 liegen.");
            var matches=inventory.Where(item=>ForgeIdentity.ItemToken(context.Session,item)==plan.ItemToken).ToArray();
            if(matches.Length!=1)throw new InvalidOperationException("Zielitem wurde verändert oder verschoben. Bitte neu vormerken.");
            var raw=matches[0];object pointer,count,encoded;
            if(!raw.TryGetValue("enchantmentAddress",out pointer)||!raw.TryGetValue("enchantmentCount",out count)||Convert.ToInt32(count)!=9||!raw.TryGetValue("enchantmentBytes",out encoded))
                throw new InvalidOperationException("Das Item hat keine unterstützten drei Verzauberungsplätze.");
            if(!ForgeReader.SupportsEnchantment(plan.EnchantmentTypeId,ForgeReader.ItemCategoryBits(raw)))throw new InvalidOperationException("Diese Verzauberung passt nicht zum Item oder ist nicht freigegeben.");
            string key=plan.ItemToken+"/"+plan.Group;if(!groups.Add(key))throw new InvalidOperationException("Derselbe Item-Platz ist mehrfach vorgemerkt. Bitte einen Entwurf entfernen.");
            byte[] all=Convert.FromBase64String((string)encoded);if(all.Length!=144)throw new InvalidOperationException("Unerwartete Verzauberungsstruktur.");
            byte[] before=new byte[48];Array.Copy(all,(plan.Group-1)*48,before,0,48);
            batch.Patches.Add(new ForgePatch{Address=Convert.ToInt64(pointer)+(plan.Group-1)*48,Before=before,
                After=EnchantmentGroup(before,plan.EnchantmentTypeId,plan.Level),Item=raw,Label=plan.Label??"Verzauberung"});
        }
        foreach(var amount in amounts) {
            object rawCurrencies;if(!context.Data.TryGetValue("nativeCurrencies",out rawCurrencies))throw new InvalidOperationException("Währungsspeicher ist nicht bestätigt.");
            int id=amount.Key=="emeralds"?5294:5301;
            var rows=((IEnumerable<Dictionary<string,object>>)rawCurrencies).Where(row=>Convert.ToInt32(row["typeId"])==id&&Convert.ToInt32(row["nameNumber"])==0).ToArray();
            if(rows.Length!=1)throw new InvalidOperationException("Währungseintrag nicht eindeutig vorhanden; kein neuer Eintrag wird angelegt.");
            int current=Convert.ToInt32(rows[0]["count"]),next=AddCurrency(current,amount.Value);
            batch.Patches.Add(new ForgePatch{Address=Convert.ToInt64(rows[0]["valueAddress"]),Before=BitConverter.GetBytes(current),After=BitConverter.GetBytes(next),
                CurrencyType=id,SourcePlans=currencyPlans[amount.Key],Label=amount.Key+" +"+amount.Value});
        }
        foreach(var patch in batch.Patches)if(!ForgeMemory.IsPointer(patch.Address))throw new InvalidOperationException("Ungültiges Änderungsziel.");
        return batch;
    }
    private static string Encode(bool success,string message,int count,bool partial,bool writeAttempted) {
        return new JavaScriptSerializer().Serialize(new{success=success,message=message,appliedCount=count,partial=partial,writeAttempted=writeAttempted});
    }
    public static string PreviewJson(string sessionToken,ForgePlan[] plans) {
        if(plans!=null&&plans.Any(p=>p!=null&&p.Kind=="createItem"))return ForgeItemCreation.PreviewJson(sessionToken,plans);
        try {using(var context=ForgeContext.Open()) {var batch=Prepare(context,sessionToken,plans);
            using(var sink=new ForgeLiveSink(context))foreach(var patch in batch.Patches){sink.Guard(patch);if(!ForgeCommitter.Equal(sink.Read(patch.Address,patch.Before.Length),patch.Before))throw new InvalidOperationException("Werte haben sich geändert.");}
            return Encode(true,batch.PlanCount+" Aktionen geprüft. Nichts geschrieben.",0,false,false);
        }}catch(Exception e){return Encode(false,e.Message,0,false,false);}
    }
    // Called only by the manual Apply button. Startup, timers and tests use PreviewJson.
    public static string ApplyJson(string sessionToken,ForgePlan[] plans) {
        if(Interlocked.CompareExchange(ref applying,1,0)!=0)return Encode(false,"Ein Anwenden läuft bereits.",0,false,false);
        string history=null;
        try {
          if(plans!=null&&plans.Any(p=>p!=null&&p.Kind=="createItem"))return ForgeItemCreation.ApplyJson(sessionToken,plans);
          using(var context=ForgeContext.Open()) {
            var batch=Prepare(context,sessionToken,plans);
            string folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"apply-history");Directory.CreateDirectory(folder);
            history=Path.Combine(folder,DateTime.UtcNow.ToString("yyyyMMdd-HHmmssfff",CultureInfo.InvariantCulture)+"-"+Guid.NewGuid().ToString("N")+".jsonl");
            var json=new JavaScriptSerializer();
            File.WriteAllText(history,json.Serialize(new {status="prepared",at=DateTime.UtcNow.ToString("o"),processId=context.Game.Id,
                patches=batch.Patches.Select(p=>new{label=p.Label,address=p.Address,before=Convert.ToBase64String(p.Before),after=Convert.ToBase64String(p.After)}).ToArray()}));
            ForgeCommitResult result;using(var sink=new ForgeLiveSink(context))result=ForgeCommitter.Execute(batch,sink);
            try {File.AppendAllText(history,"\n"+Encode(result.Success,result.Message,result.AppliedCount,result.Partial,result.WriteAttempted));}
            catch {result.Message+=" Das lokale Protokoll konnte nicht vervollständigt werden.";}
            return Encode(result.Success,result.Message,result.AppliedCount,result.Partial,result.WriteAttempted);
        }}catch(Exception e){return Encode(false,e.Message,0,false,false);}
        finally {Interlocked.Exchange(ref applying,0);}
    }
}
