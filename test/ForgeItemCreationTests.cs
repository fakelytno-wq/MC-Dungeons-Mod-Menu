using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
class ForgeItemCreationTests {
 static int passed;
 static void Check(bool value,string label){if(!value)throw new Exception(label);passed++;Console.WriteLine("PASS "+label);}
 static void Reject(Action action,string label){try{action();}catch(InvalidOperationException){Check(true,label);return;}throw new Exception(label);}
 static int Main() {
  try {
   for(int p=1;p<=263;p++)Check(ForgeReader.DisplayPower(ForgeItemCreation.RawPower(p))==p,"power round trip "+p);
   Reject(()=>ForgeItemCreation.RawPower(0),"zero power rejected");Reject(()=>ForgeItemCreation.RawPower(264),"excess power rejected");
   var catalog=ForgeReader.ItemCatalog();Check(catalog.Count>=89,"confirmed catalog loaded");
   foreach(var row in catalog){int id=Convert.ToInt32(row["typeId"]),rarity=Convert.ToInt32(row["rarityId"]);Check(ForgeReader.NewItemTechnicalName(id,rarity)==(string)row["internalName"],"catalog identity "+id);byte[] ench=ForgeReader.NewItemEnchantments(id);Check(ench.Length==144,"bounded enchantments "+id);var ids=Enumerable.Range(0,9).Select(i=>ench[i*16]).Where(x=>x!=0).ToArray();Check(ids.Length==0||ids.Distinct().Count()==9,"distinct candidates "+id);Check(Enumerable.Range(0,9).All(i=>BitConverter.ToInt32(ench,i*16+4)==0),"uninvested candidates "+id);}
   Reject(()=>ForgeReader.NewItemTechnicalName(-1,0),"unknown item rejected");
   var a=new Dictionary<string,object>();int value=1;foreach(string k in new[]{"world","instance","local","controller","pawn","stash"})a[k]=(long)value++;
   var context=new ForgeContext{ModuleBase=123456,Data=new Dictionary<string,object>{{"anchors",a}}};
   int type=Convert.ToInt32(catalog[0]["typeId"]),rare=Convert.ToInt32(catalog[0]["rarityId"]);
   byte[] request=ForgeItemCreation.BuildRequest(context,new ForgePlan{NewItemTypeId=type,Power=135,Rarity=rare},new long[]{10,20,30},false);
   Check(request.Length==280,"IPC size");Check(BitConverter.ToInt64(request,24)==123456,"IPC module base");Check(BitConverter.ToInt64(request,72)==6,"IPC stash identity");Check(BitConverter.ToInt64(request,80)==10,"IPC add function");Check(BitConverter.ToInt32(request,104)==type&&BitConverter.ToInt32(request,108)==135,"IPC item specification");Check(BitConverter.ToInt32(request,116)==0,"IPC no attempted write before execution");
   string temp=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-results","backup-fixture-"+Guid.NewGuid().ToString("N"));string saves=Path.Combine(temp,"saves");Directory.CreateDirectory(Path.Combine(saves,"Characters"));File.WriteAllBytes(Path.Combine(saves,"Characters","hero.dat"),new byte[]{0,255,1,7});File.WriteAllText(Path.Combine(saves,"savefile.dat"),"opaque fixture");
   string backup=ForgeItemCreation.BackupSaves(Path.Combine(temp,"backups"),new[]{saves});Check(File.ReadAllBytes(Path.Combine(backup,"root-0","Characters","hero.dat")).SequenceEqual(new byte[]{0,255,1,7}),"opaque character backup preserved");Check(File.Exists(Path.Combine(backup,"manifest.json")),"backup manifest saved");Check(File.ReadAllText(Path.Combine(saves,"savefile.dat"))=="opaque fixture","source save unchanged");
   Reject(()=>ForgeItemCreation.BackupSaves(Path.Combine(temp,"bad"),new[]{Path.Combine(temp,"missing")}),"missing saves block creation");
   string runtime=Path.Combine(temp,"runtime"),logs=Path.Combine(runtime,"Saved","Logs");Directory.CreateDirectory(logs);string cef=Path.Combine(logs,"cef3.log");File.WriteAllText(cef,"locked runtime log");
   using(var locked=new FileStream(cef,FileMode.Open,FileAccess.ReadWrite,FileShare.None)) {
    string clean=ForgeItemCreation.BackupSaves(Path.Combine(temp,"runtime-backup"),new[]{runtime,saves,saves});
    Check(File.Exists(Path.Combine(clean,"root-0","Characters","hero.dat")),"locked cef3.log does not prevent save backup");
    Check(Directory.GetFiles(clean,"*.log",SearchOption.AllDirectories).Length==0,"runtime logs excluded");
    Check(Directory.GetDirectories(clean,"root-*").Length==1,"duplicate profile roots copied once");
   }
   string profileLog=Path.Combine(saves,"session.log");File.WriteAllText(profileLog,"not a save");
   using(var locked=new FileStream(profileLog,FileMode.Open,FileAccess.ReadWrite,FileShare.None)) {
    string clean=ForgeItemCreation.BackupSaves(Path.Combine(temp,"profile-log-backup"),new[]{saves});
    Check(!File.Exists(Path.Combine(clean,"root-0","session.log")),"locked log inside profile excluded");
   }
   using(var locked=new FileStream(Path.Combine(saves,"Characters","hero.dat"),FileMode.Open,FileAccess.ReadWrite,FileShare.None)) {
    bool rejected=false;try{ForgeItemCreation.BackupSaves(Path.Combine(temp,"locked-save"),new[]{saves});}catch(IOException){rejected=true;}
    Check(rejected,"locked required character save still blocks creation");
   }
   Reject(()=>ForgeItemCreation.BackupSaves(Path.Combine(temp,"runtime-only"),new[]{runtime}),"runtime-only root is not accepted as a save profile");
   Console.WriteLine(passed+" checks passed");return 0;
  }catch(Exception e){Console.WriteLine(e);return 1;}
 }
}
