using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace EmeraldForgeDesktop {
    internal sealed partial class ForgeWindow {
        private readonly Dictionary<Control,string> languageSources=new Dictionary<Control,string>();
        private readonly HashSet<Control> languageBound=new HashSet<Control>();
        private bool translating;
        private ComboBox languageSelector;
        private static readonly string[] CategoryKeys={"Alle Kategorien","Nahkampf","Fernkampf","Rüstung","Artefakt / Verbrauchsitem","Unbekannt"};
        private static readonly string[] RarityKeys={"Alle Seltenheiten","Gewöhnlich","Selten","Einzigartig"};
        private static string T(string german) {return ForgeLanguage.Text(german);}

        private void InitializeLanguage() {
            if(!smoke)try {ForgeLanguage.English=File.ReadAllText(LanguageSettingsPath()).Trim()=="en";}catch(IOException){}catch(UnauthorizedAccessException){}
            Panel holder=new Panel {Dock=DockStyle.Bottom,Height=78};
            Label label=L("SPRACHE",8,Muted);label.SetBounds(0,0,180,22);
            languageSelector=Combo();languageSelector.Items.AddRange(new object[]{"Deutsch","English"});languageSelector.SetBounds(0,24,180,30);
            languageSelector.SelectedIndex=ForgeLanguage.English?1:0;languageSelector.AccessibleName="Deutsch / English";
            holder.Controls.Add(label);holder.Controls.Add(languageSelector);liveNavigation.Parent.Controls.Add(holder);
            BindLanguage(this);
            languageSelector.SelectedIndexChanged+=delegate {
                if(applying){languageSelector.SelectedIndex=ForgeLanguage.English?1:0;return;}
                ForgeLanguage.English=languageSelector.SelectedIndex==1;
                ApplyLanguage();
                if(!smoke)try {File.WriteAllText(LanguageSettingsPath(),ForgeLanguage.English?"en":"de");}catch(IOException){}catch(UnauthorizedAccessException){}
            };
            ApplyLanguage();
        }
        private static string LanguageSettingsPath(){return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"language.txt");}
        private void BindLanguage(Control control) {
            if(!languageBound.Add(control))return;
            if(control is Label || control is Button || control is CheckBox || control is Form) {
                languageSources[control]=control.Text;
                control.TextChanged+=LanguageTextChanged;
                TranslateControl(control);
            }
            control.ControlAdded+=LanguageControlAdded;
            control.ControlRemoved+=LanguageControlRemoved;
            foreach(Control child in control.Controls)BindLanguage(child);
        }
        private void UnbindLanguage(Control control) {
            control.TextChanged-=LanguageTextChanged;
            control.ControlAdded-=LanguageControlAdded;
            control.ControlRemoved-=LanguageControlRemoved;
            languageSources.Remove(control);languageBound.Remove(control);
            foreach(Control child in control.Controls)UnbindLanguage(child);
        }
        private void LanguageControlAdded(object sender,ControlEventArgs e){BindLanguage(e.Control);}
        private void LanguageControlRemoved(object sender,ControlEventArgs e){UnbindLanguage(e.Control);}
        private void LanguageTextChanged(object sender,EventArgs e) {
            if(translating)return;
            Control control=(Control)sender;languageSources[control]=control.Text;TranslateControl(control);
        }
        private void TranslateControl(Control control) {
            string source;if(!languageSources.TryGetValue(control,out source))return;
            bool previous=translating;translating=true;
            try {control.Text=T(source);} finally {translating=previous;}
        }
        private static void TranslateOptions(ComboBox combo,string[] keys) {
            int selected=combo.SelectedIndex;
            combo.BeginUpdate();combo.Items.Clear();foreach(string key in keys)combo.Items.Add(T(key));combo.SelectedIndex=selected;combo.EndUpdate();
        }
        private void ApplyLanguage() {
            SuspendLayout();
            try {
                foreach(Control control in languageSources.Keys.ToArray())TranslateControl(control);
                populating=true;
                try {TranslateOptions(category,CategoryKeys);TranslateOptions(rarity,RarityKeys);TranslateOptions(actionGroup,new[]{"Platz 1","Platz 2","Platz 3"});}
                finally {populating=false;}
                inventory.Columns["Staerke"].HeaderText=T("STÄRKE");
                inventory.Columns["Seltenheit"].HeaderText=T("SELTENHEIT");
                inventory.Columns["Slot"].HeaderText=T("BEREICH");
                if(latest!=null) {
                    emeralds.Text=Money(Value(latest,"emeralds"));gold.Text=Money(Value(latest,"gold"));
                    itemCount.Text=items.Count.ToString(ForgeLanguage.Culture);
                }
                RenderInventory();PopulateActions();RenderPlans();Navigate(currentPage);OnLanguageChanged();
            } finally {ResumeLayout(true);}
        }
        partial void OnLanguageChanged();
        private string LocalizedPlanLabel(ForgePlan plan) {
            if(plan.Kind=="emeralds")return "+"+plan.Amount.ToString("N0",ForgeLanguage.Culture)+T(" Smaragde");
            if(plan.Kind=="gold")return "+"+plan.Amount.ToString("N0",ForgeLanguage.Culture)+" Gold";
            if(plan.Kind=="createItem") {
                Dictionary<string,object> item=creationCatalog.FirstOrDefault(entry=>Int(entry,"typeId",-1)==plan.NewItemTypeId);
                if(item!=null)return "＋ "+ItemName(item)+" · "+T("Stärke ")+plan.Power+" · "+T(RarityKeys[Math.Max(0,Math.Min(2,plan.Rarity))+1]);
            }
            if(plan.Kind=="enchantment") {
                Dictionary<string,object> item=items.FirstOrDefault(entry=>Get(entry,"itemToken")==plan.ItemToken);
                Dictionary<string,object> enchant=Rows(Value(latest,"enchantmentCatalog")).FirstOrDefault(entry=>Int(entry,"typeId",-1)==plan.EnchantmentTypeId);
                if(item!=null && enchant!=null)return ItemName(item)+" · "+T(Get(item,"slotLabel"))+" → "+EnchantmentName(enchant)+" "+plan.Level+" · "+T("Platz ")+plan.Group;
            }
            return T(plan.Label);
        }
        private static string EnchantmentName(Dictionary<string,object> enchant) {
            if(ForgeLanguage.English) {
                string english=Get(enchant,"nameEn");if(english.Length>0)return english;
                string technical=Get(enchant,"internalName");if(technical.Length>0)return technical;
                return "Enchantment #"+Get(enchant,"typeId");
            }
            return Get(enchant,"nameDe",Get(enchant,"name","Unbekannte Verzauberung"));
        }
        private static string Description(Dictionary<string,object> data) {
            if(ForgeLanguage.English)return Get(data,"descriptionEn","No English description available.");
            return Get(data,"descriptionDe",Get(data,"description","Keine geprüfte Beschreibung verfügbar."));
        }
    }
}
