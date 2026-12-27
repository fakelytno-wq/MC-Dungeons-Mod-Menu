using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

// Original, read-only reader. Layout hypotheses are documented in LIVE-RESEARCH.md.
// This class deliberately has no API for modifying the target process.
public sealed class ForgeMemory : IDisposable {
    [DllImport("kernel32.dll", SetLastError=true)]
    private static extern IntPtr OpenProcess(uint rights, bool inherit, uint processId);
    [DllImport("kernel32.dll", SetLastError=true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ReadProcessMemory(IntPtr process, IntPtr address,
        [Out] byte[] buffer, UIntPtr size, out UIntPtr bytesRead);
    [DllImport("kernel32.dll", SetLastError=true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);
    private IntPtr handle;
    private Dictionary<int,string> nameCache=new Dictionary<int,string>();
    public ForgeMemory(int processId) {
        handle = OpenProcess(0x1010, false, (uint)processId);
        if (handle == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
    }
    public void Dispose() { if (handle != IntPtr.Zero) { CloseHandle(handle); handle=IntPtr.Zero; } }
    public static bool IsPointer(long address) { return address >= 65536 && address < 0x00007FFFFFFFFFFF; }
    public byte[] Bytes(long address, int length) {
        if (!IsPointer(address) || length < 1 || length > 65536) throw new InvalidOperationException("Invalid bounded read.");
        byte[] buffer = new byte[length]; UIntPtr read;
        if (!ReadProcessMemory(handle, new IntPtr(address), buffer, new UIntPtr((uint)length), out read) || read.ToUInt64() != (ulong)length)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Process memory read failed.");
        return buffer;
    }
    public long Ptr(long address) { return BitConverter.ToInt64(Bytes(address,8),0); }
    public int Int(long address) { return BitConverter.ToInt32(Bytes(address,4),0); }
    public float Float(long address) { return BitConverter.ToSingle(Bytes(address,4),0); }
    public int Byte(long address) { return Bytes(address,1)[0]; }
    public long RequiredPointer(long address, string label) {
        long value=Ptr(address); if(!IsPointer(value)) throw new InvalidOperationException("Unavailable pointer: "+label); return value;
    }
    public object[] ArrayHeader(long address, int limit) {
        byte[] b=Bytes(address,16);long data=BitConverter.ToInt64(b,0);
        int count=BitConverter.ToInt32(b,8), capacity=BitConverter.ToInt32(b,12);
        if(count<0 || capacity<count || capacity>limit || (count>0 && !IsPointer(data)))
            throw new InvalidOperationException("Array header validation failed.");
        return new object[]{data,count,capacity};
    }
    private void RequireCode(long moduleBase, int offset, byte[] expected) {
        byte[] actual=Bytes(moduleBase+offset,expected.Length);
        for(int i=0;i<expected.Length;i++) if(actual[i]!=expected[i]) throw new InvalidOperationException("Getter signature mismatch; currency reading disabled.");
    }
    public string Name(long moduleBase,int index) {
        string cached;if(nameCache.TryGetValue(index,out cached))return cached;
        if(index<0||index>10000000)throw new InvalidOperationException("Invalid name index.");
        RequireCode(moduleBase,0x10C3490,new byte[]{0x48,0x83,0xEC,0x28,0x48,0x8B,0x05,0x1D,0xDF,0x58,0x03});
        long array=RequiredPointer(moduleBase+0x46513B8,"nameArray");
        long chunk=RequiredPointer(array+(index/16384)*8,"nameChunk");
        long entry=RequiredPointer(chunk+(index%16384)*8,"nameEntry");
        int header=Int(entry+8);
        if((header>>1)!=index)throw new InvalidOperationException("Name index identity mismatch.");
        bool wide=(header&1)!=0;var bytes=new List<byte>();
        for(int i=0;i<512;i++) {
            byte[] unit=Bytes(entry+12+i*(wide?2:1),wide?2:1);
            if(unit[0]==0&&(!wide||unit[1]==0)){string name=(wide?Encoding.Unicode:Encoding.UTF8).GetString(bytes.ToArray());nameCache[index]=name;return name;}
            bytes.AddRange(unit);
        }
        throw new InvalidOperationException("Name length limit exceeded.");
    }
    private List<Dictionary<string,object>> ReadCurrencies(long moduleBase,long wallet) {
        // Independently traced from this running Store binary's Balance getter.
        // We reproduce only its loads; no target function is invoked.
        RequireCode(moduleBase,0x7F6F00,new byte[]{0x48,0x8B,0x81,0xE0,0x0E,0,0,0xC3});
        RequireCode(moduleBase,0x9AE8E0,new byte[]{0x48,0x8B,0x89,0,1,0,0,0xE9,0x94,0x48,0x43,0});
        RequireCode(moduleBase,0xDE3180,new byte[]{0x4C,0x8B,0x89,0,1,0,0,0x48,0x8B,0x89,0xF8,0,0,0,0x48,0x8B,0x02});
        long owner=RequiredPointer(wallet+0xE8,"walletOwner");
        long account=RequiredPointer(owner+0xEE0,"currencyAccount");
        long profile=RequiredPointer(account+0x100,"currencyProfile");
        long begin=Ptr(profile+0xF8),end=Ptr(profile+0x100);
        if(!IsPointer(begin)||!IsPointer(end)||end<begin||(end-begin)%12!=0||(end-begin)/12>64)
            throw new InvalidOperationException("Native currency range validation failed.");
        var rows=new List<Dictionary<string,object>>();
        byte[] firstRead=begin==end?new byte[0]:Bytes(begin,(int)(end-begin));
        for(long address=begin;address<end;address+=12) {
            int offset=(int)(address-begin);
            int id=BitConverter.ToInt32(firstRead,offset),number=BitConverter.ToInt32(firstRead,offset+4),value=BitConverter.ToInt32(firstRead,offset+8);
            if(id<0||id>100000000||number<0||value<0)throw new InvalidOperationException("Native currency entry validation failed.");
            rows.Add(new Dictionary<string,object>{{"typeId",id},{"nameNumber",number},{"count",value},{"valueAddress",address+8},{"profileAddress",profile}});
        }
        if(Ptr(profile+0xF8)!=begin||Ptr(profile+0x100)!=end)throw new InvalidOperationException("Currency range changed; retry.");
        if(firstRead.Length>0) {
            byte[] secondRead=Bytes(begin,firstRead.Length);
            for(int i=0;i<firstRead.Length;i++) if(firstRead[i]!=secondRead[i])throw new InvalidOperationException("Currency entries changed; retry.");
        }
        return rows;
    }
    private List<Dictionary<string,object>> ReadEnchantments(long itemData,out long arrayAddress,out int arrayCount,out string arrayBytes) {
        object[] header=ArrayHeader(itemData+0x18,64);
        arrayAddress=(long)header[0];arrayCount=(int)header[1];arrayBytes="";
        if((int)header[1]>9)throw new InvalidOperationException("Unsupported enchantment array size.");
        var enchantments=new List<Dictionary<string,object>>();
        byte[] before=(int)header[1]==0?new byte[0]:Bytes((long)header[0],(int)header[1]*16);
        arrayBytes=Convert.ToBase64String(before);
        for(int i=0;i<(int)header[1];i++) {
            int offset=i*16,type=before[offset],level=BitConverter.ToInt32(before,offset+4),invested=BitConverter.ToInt32(before,offset+8);
            if(type==0)continue;
            // The final eight bytes contain flags/padding on this build. Do not
            // misinterpret uninitialised padding as invested enchantment points.
            if(level<0||level>1000)throw new InvalidOperationException("Enchantment entry validation failed.");
            enchantments.Add(new Dictionary<string,object>{{"index",i},{"group",i/3+1},{"typeId",type},{"level",level},{"active",level>0},{"gilded",false}});
        }
        object[] after=ArrayHeader(itemData+0x18,64);
        if((long)after[0]!=(long)header[0]||(int)after[1]!=(int)header[1])throw new InvalidOperationException("Enchantments changed during read.");
        if(before.Length>0) {
            byte[] verify=Bytes((long)header[0],before.Length);
            for(int i=0;i<before.Length;i++)if(before[i]!=verify[i])throw new InvalidOperationException("Enchantment values changed during read.");
        }
        if(Byte(itemData+0x60)!=0) {
            byte[] gilded=Bytes(itemData+0x64,16);int type=gilded[0],level=BitConverter.ToInt32(gilded,4);
            if(type>0 && level>=0 && level<=1000)enchantments.Add(new Dictionary<string,object>{{"index",-1},{"group",0},{"typeId",type},{"level",level},{"active",level>0},{"investedPoints",0},{"gilded",true}});
        }
        return enchantments;
    }
    private Dictionary<string,object> ReadItem(long moduleBase,long item,int slot,string location) {
        if(!IsPointer(item))throw new InvalidOperationException("Invalid inventory item.");
        long data=item+0x28;
        byte[] identity=Bytes(data,0x18);
        float power=BitConverter.ToSingle(identity,0x14);int rarity=Byte(data+0x38), id=BitConverter.ToInt32(identity,0xC),displayId=BitConverter.ToInt32(identity,0);
        if(float.IsNaN(power)||float.IsInfinity(power)||power<0||power>1000000||rarity>2||id<0||id>100000000)
            throw new InvalidOperationException("Inventory item layout validation failed.");
        var row=new Dictionary<string,object>{{"slot",slot},{"serializedId",id},{"displayId",displayId},{"powerRaw",power},{"rarity",rarity},{"location",location},{"itemAddress",item}};
        try {row["internalName"]=Name(moduleBase,id);}catch(Exception e){row["nameError"]=e.Message;}
        try {
            long address;int count;string bytes;
            row["enchantments"]=ReadEnchantments(data,out address,out count,out bytes);
            row["enchantmentAddress"]=address;row["enchantmentCount"]=count;row["enchantmentBytes"]=bytes;
        }catch(Exception e){row["enchantments"]=null;row["enchantmentError"]=e.Message;}
        byte[] verify=Bytes(data,0x18);
        for(int i=0;i<identity.Length;i++)if(identity[i]!=verify[i])throw new InvalidOperationException("Item changed during read; retry.");
        if(Byte(data+0x38)!=rarity)throw new InvalidOperationException("Item rarity changed during read; retry.");
        return row;
    }
    private List<Dictionary<string,object>> ReadEquipment(long moduleBase,int moduleSize,long stash,int firstSlot) {
        object[] header=ArrayHeader(stash+0x320,64);
        if((int)header[1]>16)throw new InvalidOperationException("Unsupported equipment map size.");
        var items=new List<Dictionary<string,object>>();var keys=new HashSet<int>();
        for(int i=0;i<(int)header[1];i++) {
            long entry=(long)header[0]+i*24;int key=Byte(entry);
            long slot=Ptr(entry+8);
            if(slot==0)continue;
            if(key>5||!keys.Add(key)||!IsPointer(slot))throw new InvalidOperationException("Equipment slot validation failed.");
            long vtable=Ptr(slot);
            if(vtable<moduleBase||vtable>=moduleBase+moduleSize)throw new InvalidOperationException("Equipment object validation failed.");
            long item=Ptr(slot+0x30);if(item==0)continue;
            var row=ReadItem(moduleBase,item,firstSlot+key,"equipped");row["equipmentKey"]=key;items.Add(row);
        }
        object[] after=ArrayHeader(stash+0x320,64);
        if((long)after[0]!=(long)header[0]||(int)after[1]!=(int)header[1])throw new InvalidOperationException("Equipment changed during read.");
        return items;
    }
    public Dictionary<string,object> Snapshot(long moduleBase, int moduleSize) {
        var result=new Dictionary<string,object>();
        long world=RequiredPointer(moduleBase+0x47540B0,"world");
        long instance=RequiredPointer(world+0x160,"gameInstance");
        object[] players=ArrayHeader(instance+0x38,4);
        if((int)players[1]!=1) throw new InvalidOperationException("Exactly one local player required.");
        long local=RequiredPointer((long)players[0],"localPlayer");
        long controller=RequiredPointer(local+0x30,"controller");
        long pawn=RequiredPointer(controller+0x360,"pawn");
        long stash=RequiredPointer(pawn+0xEC0,"itemStash");
        long wallet=RequiredPointer(pawn+0xE78,"wallet");
        foreach(long obj in new long[]{world,instance,local,controller,pawn,stash,wallet}) {
            long vtable=Ptr(obj);
            if(vtable<moduleBase || vtable>=moduleBase+moduleSize) throw new InvalidOperationException("Object vtable validation failed.");
        }
        result["anchors"]=new Dictionary<string,object>{{"world",world},{"instance",instance},{"local",local},{"controller",controller},{"pawn",pawn},{"stash",stash},{"wallet",wallet}};
        object[] inventory=ArrayHeader(stash+0x300,4096);
        var items=new List<Dictionary<string,object>>();
        int empty=0;
        for(int i=0;i<(int)inventory[1];i++) {
            long slot=Ptr((long)inventory[0]+i*8);
            if(slot==0){empty++;continue;}
            if(!IsPointer(slot)) throw new InvalidOperationException("Invalid inventory slot.");
            long item=Ptr(slot+0x30);
            if(item==0){empty++;continue;}
            items.Add(ReadItem(moduleBase,item,i,"inventory"));
        }
        object[] verify=ArrayHeader(stash+0x300,4096);
        if((long)verify[0]!=(long)inventory[0]||(int)verify[1]!=(int)inventory[1]||Ptr(controller+0x360)!=pawn||Ptr(moduleBase+0x47540B0)!=world)
            throw new InvalidOperationException("Game state changed while reading; retry.");
        result["inventory"]=items;result["inventorySlots"]=(int)inventory[1];result["emptySlots"]=empty;
        result["backpackSlots"]=(int)inventory[1];
        try {
            var equipped=ReadEquipment(moduleBase,moduleSize,stash,(int)inventory[1]);
            items.AddRange(equipped);result["inventorySlots"]=(int)inventory[1]+6;
            result["emptySlots"]=empty+6-equipped.Count;result["equippedCount"]=equipped.Count;
        }catch(Exception e){result["equipmentError"]=e.Message;}
        // Currency slots are a hypothesis and are never labeled as emeralds without identifying their type.
        var currencies=new List<Dictionary<string,object>>();
        try {
            object[] slots=ArrayHeader(wallet+0x130,64);
            result["currencySlotCount"]=(int)slots[1];
            for(int i=0;i<(int)slots[1];i++) {
                long slot=RequiredPointer((long)slots[0]+i*8,"currencySlot");
                currencies.Add(new Dictionary<string,object>{{"slot",i},{"address",slot},{"count",Int(slot+0x1FC)}});
            }
        }catch(Exception e){result["currencyError"]=e.Message;}
        result["currencySlots"]=currencies;
        try {
            var nativeCurrencies=ReadCurrencies(moduleBase,wallet);result["nativeCurrencies"]=nativeCurrencies;
            if(nativeCurrencies.Count>0)result["currencyProfile"]=nativeCurrencies[0]["profileAddress"];
        }
        catch(Exception e) { result["nativeCurrencyError"]=e.Message; }
        return result;
    }
}
