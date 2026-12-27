using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

public static class ForgeReader {
    private static readonly HashSet<int> UnsupportedEnchantments=new HashSet<int>{18,11,34,42,33,13,79,49,74,85,63,59,150,153,99,130,126,154,138,139,151,118,131,41};
    private static readonly JavaScriptSerializer Json=new JavaScriptSerializer {MaxJsonLength=8000000,RecursionLimit=100};
    private static readonly string Root=AppDomain.CurrentDomain.BaseDirectory;
    private static readonly Dictionary<string,object> Items=Load("data/items.json");
    private static readonly Dictionary<string,object> LocalItems=Load("data/localized-items.json");
    private static readonly Dictionary<string,object> Enchants=Load("data/enchantments.json");
    private static readonly Dictionary<string,object> LocalEnchants=Load("data/localized-enchantments.json");
    private static Dictionary<string,object> Load(string relative) {
        string resource=relative.Replace('/','.');
        using(Stream stream=Assembly.GetExecutingAssembly().GetManifestResourceStream(resource)) {
            if(stream!=null)using(var reader=new StreamReader(stream))return Json.Deserialize<Dictionary<string,object>>(reader.ReadToEnd());
        }
        string path=Path.Combine(Root,relative.Replace('/',Path.DirectorySeparatorChar));
        return File.Exists(path)?Json.Deserialize<Dictionary<string,object>>(File.ReadAllText(path)):new Dictionary<string,object>();
    }
    private static object Get(Dictionary<string,object> map,string key) {object value;return map!=null&&map.TryGetValue(key,out value)?value:null;}
    private static Dictionary<string,object> Map(object value) {return value as Dictionary<string,object>??new Dictionary<string,object>();}
    private static string Text(object value) {return value==null?"":Convert.ToString(value,CultureInfo.InvariantCulture);}
    private static int Int(object value) {return Convert.ToInt32(value,CultureInfo.InvariantCulture);}
    private static double Number(object value) {return Convert.ToDouble(value,CultureInfo.InvariantCulture);}
    private static Dictionary<string,object> Entry(Dictionary<string,object> map,int id) {return Map(Get(map,id.ToString(CultureInfo.InvariantCulture)));}
    public static int DisplayPower(double raw) {
        if(Double.IsNaN(raw)||Double.IsInfinity(raw)||raw<0||raw>1000000)throw new InvalidOperationException("Ungültige Item-Stärke.");
        return raw<=0?0:(int)Math.Floor((Math.Max(1,raw)-1+0.00001)*10)+1;
    }
    private static string Category(string technical,Dictionary<string,object> reference) {
        string name=Text(Get(reference,"category"));
        if(name=="Melee")return "Nahkampf";if(name=="Ranged")return "Fernkampf";
        if(name=="Armor")return "Rüstung";if(name=="Artifact/Consumable")return "Artefakt / Verbrauchsitem";
        if(technical.StartsWith("Claymore",StringComparison.Ordinal))return "Nahkampf";
        return "Unbekannt";
    }
    private static string IconPath(Dictionary<string,object> localized) {
        string value=Text(Get(localized,"iconPath"));if(String.IsNullOrWhiteSpace(value))return "";
        string normalized=value.Replace('\\','/').TrimStart('/');
        if(normalized.Contains("..")||Path.IsPathRooted(value))return "";
        string resource=normalized.Replace('/','.');
        if(Assembly.GetExecutingAssembly().GetManifestResourceInfo(resource)!=null)return "resource:"+resource;
        string full=Path.GetFullPath(Path.Combine(Root,normalized.Replace('/',Path.DirectorySeparatorChar)));
        return full.StartsWith(Root,StringComparison.OrdinalIgnoreCase)&&File.Exists(full)?full:"";
    }
    private static Dictionary<string,object> Enchantment(Dictionary<string,object> raw) {
        int id=Int(Get(raw,"typeId"));var info=Entry(Enchants,id);var localized=Entry(LocalEnchants,id);
        string name=Text(Get(localized,"nameDe"));
        if(String.IsNullOrWhiteSpace(name))name=Text(Get(info,"nameEn"));
        if(String.IsNullOrWhiteSpace(name))name="Unbekannte Verzauberung #"+id;
        return new Dictionary<string,object>{{"typeId",id},{"name",name},{"nameDe",name},{"nameEn",Text(Get(info,"nameEn"))},{"level",Int(Get(raw,"level"))},
            {"active",Get(raw,"active")??false},{"group",Get(raw,"group")??0},{"gilded",Get(raw,"gilded")??false},
            {"description",Text(Get(localized,"descriptionDe"))},{"categoryBits",Get(info,"categoryBits")??0}};
    }
    private static List<Dictionary<string,object>> EnchantmentCatalog() {
        var catalog=new List<Dictionary<string,object>>();
        foreach(var pair in Enchants) {
            int id;if(!Int32.TryParse(pair.Key,out id))continue;
            if(UnsupportedEnchantments.Contains(id))continue;
            if(String.IsNullOrWhiteSpace(Text(Get(Entry(LocalEnchants,id),"nameDe"))))continue;
            var raw=new Dictionary<string,object>{{"typeId",id},{"level",0}};
            catalog.Add(Enchantment(raw));
        }
        return catalog.OrderBy(e=>Text(e["name"]),StringComparer.CurrentCultureIgnoreCase).ToList();
    }
    public static List<Dictionary<string,object>> ItemCatalog() {
        var catalog=new List<Dictionary<string,object>>();
        foreach(var pair in LocalItems) {
            int id;if(!Int32.TryParse(pair.Key,out id))continue;
            var local=Map(pair.Value);var reference=Entry(Items,id);
            string technical=Text(Get(local,"internalName")),name=Text(Get(local,"nameDe"));
            if(name.Length==0||technical.Length==0||!Convert.ToBoolean(Get(local,"identityVerified")??false))continue;
            string category=Category(technical,reference);
            if(category=="Unbekannt"||technical.Contains("Consumable"))continue;
            bool unique=technical.Contains("_Unique")||technical.Contains("_Spooky");
            catalog.Add(new Dictionary<string,object>{{"typeId",id},{"nameDe",name},{"nameEn",EnglishItemName(reference,local,technical)},
                {"internalName",technical},{"nameResolved",true},{"category",category},{"rarityId",unique?2:0},{"iconPath",IconPath(local)}});
        }
        return catalog.OrderBy(e=>Text(e["nameDe"]),StringComparer.CurrentCultureIgnoreCase).ToList();
    }
    private static string EnglishItemName(Dictionary<string,object> reference,Dictionary<string,object> localized,string technical) {
        string english=Text(Get(localized,"nameEn"));if(english.Length==0)english=Text(Get(reference,"nameEn"));
        return english.Length>0?english:Regex.Replace(technical,"([a-z])([A-Z])","$1 $2").Replace("_"," ");
    }
    internal static string NewItemTechnicalName(int id,int rarity) {
        var row=ItemCatalog().SingleOrDefault(e=>Int(e["typeId"])==id);
        if(row==null)throw new InvalidOperationException("Itemtyp ist nicht im bestätigten Katalog.");
        bool unique=Int(row["rarityId"])==2;
        if(rarity<0||rarity>2||(unique&&rarity!=2)||(!unique&&rarity==2))throw new InvalidOperationException("Seltenheit passt nicht zur gewählten Itemvariante.");
        return Text(row["internalName"]);
    }
    internal static byte[] NewItemEnchantments(int id) {
        var raw=new Dictionary<string,object>{{"serializedId",id},{"internalName",Text(Get(Entry(LocalItems,id),"internalName"))}};
        int bits=ItemCategoryBits(raw);var bytes=new byte[144];if(bits==0)return bytes;
        int[] types=EnchantmentCatalog().Select(e=>Int(e["typeId"])).Where(t=>SupportsEnchantment(t,bits)).Take(9).ToArray();
        if(types.Length!=9)throw new InvalidOperationException("Nicht genügend bestätigte Verzauberungsoptionen für diesen Itemtyp.");
        for(int i=0;i<9;i++)bytes[i*16]=(byte)types[i];return bytes;
    }
    internal static int ItemCategoryBits(Dictionary<string,object> raw) {
        string category=Category(Text(Get(raw,"internalName")),Entry(Items,Int(raw["serializedId"])));
        return category=="Nahkampf"?1:category=="Fernkampf"?2:category=="Rüstung"?8:0;
    }
    internal static bool SupportsEnchantment(int typeId,int categoryBits) {
        return categoryBits!=0 && !UnsupportedEnchantments.Contains(typeId) &&
            !String.IsNullOrWhiteSpace(Text(Get(Entry(LocalEnchants,typeId),"nameDe"))) &&
            (Int(Get(Entry(Enchants,typeId),"categoryBits"))&categoryBits)!=0;
    }
    public static string ReadJson() {
        var warnings=new List<string>();
        var result=new Dictionary<string,object>{{"status","unavailable"},{"mode","read-only"},{"writesEnabled",false},
            {"checkedAt",DateTime.UtcNow.ToString("o")},{"message",""},{"items",new List<object>()},{"warnings",warnings},
            {"emeralds",null},{"gold",null},{"inventorySlots",0},{"emptySlots",0},{"enchantmentCatalog",EnchantmentCatalog()},{"sessionToken",null},{"manualApplyAvailable",true}};
        try {
            Process[] games=Process.GetProcessesByName("Dungeons");
            if(games.Length!=1){foreach(var process in games)process.Dispose();throw new InvalidOperationException("Genau ein laufender Dungeons-Prozess wird benötigt. Lade deinen Charakter im Spiel.");}
            using(Process game=games[0]) {
                ProcessModule module=game.MainModule;
                Match version=Regex.Match(module.FileName,@"Microsoft\.Lovika_([0-9.]+)_",RegexOptions.IgnoreCase);
                if(!version.Success||version.Groups[1].Value!="1.17.0.0")throw new InvalidOperationException("Diese App unterstützt die geprüfte Store-Version 1.17.0.0. Andere Versionen werden nicht ausgelesen.");
                result["version"]=version.Groups[1].Value;result["processId"]=game.Id;
                result["edition"]="Microsoft Store / Xbox-App";
                Dictionary<string,object> data;
                using(var reader=new ForgeMemory(game.Id))data=reader.Snapshot(module.BaseAddress.ToInt64(),module.ModuleMemorySize);
                string session=ForgeIdentity.SessionToken(game.Id,game.StartTime.ToUniversalTime().Ticks,data);
                result["sessionToken"]=session;
                var output=new List<Dictionary<string,object>>();int missingNames=0,missingImages=0,failedEnchants=0;
                foreach(Dictionary<string,object> raw in (IEnumerable<Dictionary<string,object>>)data["inventory"]) {
                    int id=Int(raw["serializedId"]),slot=Int(raw["slot"]),rarity=Int(raw["rarity"]);
                    var reference=Entry(Items,id);var localized=Entry(LocalItems,id);
                    string technical=Text(Get(raw,"internalName"));if(technical=="")technical=Text(Get(reference,"name"));
                    string name=Text(Get(localized,"nameDe"));bool german=name!=""&&Text(Get(localized,"internalName"))==technical;
                    if(!german){missingNames++;name="Name nicht zugeordnet · "+technical;}
                    string icon=german?IconPath(localized):"";if(icon=="")missingImages++;
                    string location=Text(Get(raw,"location"));string slotLabel="Inventar · Slot "+slot;
                    if(location=="equipped") {
                        int key=Int(Get(raw,"equipmentKey"));string[] labels={"Artefakt 1","Artefakt 2","Artefakt 3","Nahkampf","Fernkampf","Rüstung"};
                        slotLabel="Getragen · "+(key>=0&&key<labels.Length?labels[key]:"Slot "+key);
                    }
                    var enchants=new List<Dictionary<string,object>>();object rawEnchants=Get(raw,"enchantments");
                    if(rawEnchants==null)failedEnchants++;
                    else foreach(Dictionary<string,object> enchant in (IEnumerable<Dictionary<string,object>>)rawEnchants)enchants.Add(Enchantment(enchant));
                    output.Add(new Dictionary<string,object>{{"slot",slot},{"slotLabel",slotLabel},{"typeId",id},{"internalName",technical},
                        {"name",name},{"nameDe",name},{"nameEn",EnglishItemName(reference,localized,technical)},{"nameResolved",german},{"descriptionDe",german?Text(Get(localized,"descriptionDe")):"Keine geprüfte Beschreibung verfügbar."},{"descriptionEn",german?Text(Get(localized,"descriptionEn")):"No verified description available."},
                        {"iconPath",icon},{"category",Category(technical,reference)},{"rarity",new[]{"Gewöhnlich","Selten","Einzigartig"}[rarity]},
                        {"rarityId",rarity},{"location",location},{"powerRaw",Number(raw["powerRaw"])},{"power",DisplayPower(Number(raw["powerRaw"]))},
                        {"itemToken",ForgeIdentity.ItemToken(session,raw)},
                        {"canEditEnchantments",Get(raw,"enchantmentError")==null && Int(Get(raw,"enchantmentCount"))==9 && Category(technical,reference)!="Artefakt / Verbrauchsitem"},
                        {"enchantments",enchants.OrderByDescending(e=>Convert.ToBoolean(e["active"])).ThenBy(e=>Int(e["group"])).ToList()},
                        {"enchantmentError",Text(Get(raw,"enchantmentError"))}});
                }
                result["items"]=output.OrderByDescending(item=>Text(item["location"])=="equipped").ThenBy(item=>Int(item["slot"])).ToList();
                result["inventorySlots"]=data["inventorySlots"];result["emptySlots"]=data["emptySlots"];
                result["equippedCount"]=Get(data,"equippedCount")??0;
                if(missingNames>0)warnings.Add(missingNames+" Items ohne geprüften deutschen Namen.");
                if(missingImages>0)warnings.Add(missingImages+" Items ohne verfügbares Originalbild.");
                if(failedEnchants>0)warnings.Add(failedEnchants+" Verzauberungsarrays nicht lesbar.");
                if(Get(data,"equipmentError")!=null)warnings.Add("Ausrüstung nicht vollständig lesbar: "+data["equipmentError"]);
                var currencies=Get(data,"nativeCurrencies") as IEnumerable<Dictionary<string,object>>;
                if(currencies!=null) {
                    foreach(var currency in new[]{new object[]{5294,"emeralds"},new object[]{5301,"gold"}}) {
                        var entries=currencies.Where(row=>Int(row["typeId"])==(int)currency[0]&&Int(row["nameNumber"])==0).ToArray();
                        if(entries.Length==1&&Int(entries[0]["count"])>=0)result[(string)currency[1]]=entries[0]["count"];
                        else warnings.Add("Währung nicht eindeutig lesbar: "+currency[1]);
                    }
                }else warnings.Add("Währungsspeicher nicht lesbar: "+Text(Get(data,"nativeCurrencyError")));
                result["status"]=result["emeralds"]==null?"partial":"ready";
                result["message"]="Anzeige ausschließlich gelesen. Änderungen nur nach manuellem Anwenden.";
            }
        }catch(Exception e) {
            result["status"]="unavailable";result["message"]=e.Message;
            result["items"]=new List<object>();result["emeralds"]=null;result["gold"]=null;
        }
        return Json.Serialize(result);
    }
}
