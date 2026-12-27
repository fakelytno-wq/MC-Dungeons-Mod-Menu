using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace EmeraldForgeDesktop {
    internal sealed partial class ForgeWindow {
        private ComboBox newItemType,newItemRarity;
        private TextBox newItemSearch;
        private NumericUpDown newItemPower;
        private PictureBox newItemImage;
        private Label newItemSummary;
        private readonly List<Dictionary<string,object>> creationCatalog=ForgeReader.ItemCatalog();
        private void BuildItemCreationPage() {
            // A separate dialog keeps the existing planner usable at minimum window size.
            Button create=B("＋  Neues Item",false);create.SetBounds(19,334,184,47);create.TextAlign=ContentAlignment.MiddleLeft;
            create.Click+=delegate {ShowItemCreator();};liveNavigation.Parent.Controls.Add(create);
        }
        private void ShowItemCreator() {
            if(applying||loading)return;
            using(var dialog=new Form {Text=T("Neues Item hinzufügen"),BackColor=Bg,ForeColor=TextColor,Font=Font,ClientSize=new Size(650,570),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false}) {
                Label title=L("Dein neues Item.",23,TextColor,FontStyle.Bold);title.SetBounds(25,20,600,45);
                Label intro=L("Itemtyp und Stärke wählen. Angelegt wird erst über Am Spiel anwenden.",10,Muted);intro.SetBounds(25,70,600,45);
                newItemSearch=new TextBox {BackColor=PanelBg,ForeColor=TextColor};newItemSearch.SetBounds(25,145,600,28);
                Label searchLabel=L("Item suchen",9,Muted);searchLabel.SetBounds(25,120,600,22);
                newItemType=Combo();newItemType.DisplayMember="Label";newItemType.SetBounds(25,188,600,32);newItemType.DropDownWidth=600;
                newItemPower=new NumericUpDown {Minimum=1,Maximum=263,Value=135,BackColor=PanelBg,ForeColor=TextColor};newItemPower.SetBounds(25,255,170,32);
                Label powerLabel=L("STÄRKE",9,Muted);powerLabel.SetBounds(25,230,170,23);
                newItemRarity=Combo();newItemRarity.SetBounds(225,255,400,32);
                Label rarityLabel=L("Seltenheit",9,Muted);rarityLabel.SetBounds(225,230,400,23);
                newItemImage=new PictureBox {SizeMode=PictureBoxSizeMode.Zoom,BackColor=PanelBg};newItemImage.SetBounds(25,310,130,120);
                newItemSummary=L("",10,Muted);newItemSummary.SetBounds(175,310,450,125);
                Label notice=L("Vor dem Anlegen wird automatisch gesichert. Bei vollem Inventar wird abgebrochen. Neue Items einzeln anwenden.",10,Gold);notice.SetBounds(25,445,600,55);
                Button stage=B("＋  Neues Item vormerken",true);stage.SetBounds(25,510,600,40);
                stage.Click+=delegate {
                    var choice=newItemType.SelectedItem as NewItemChoice;if(choice==null)return;
                    int rarity=Int(choice.Row,"rarityId",0)==2?2:newItemRarity.SelectedIndex;
                    var plan=new ForgePlan {Kind="createItem",NewItemTypeId=Int(choice.Row,"typeId",0),Power=(int)newItemPower.Value,Rarity=rarity,
                        Label="＋ "+Get(choice.Row,"nameDe")+" · Stärke "+newItemPower.Value};
                    AddPlan(plan);
                    if(plans.Any(p=>p.Kind=="createItem"&&p.NewItemTypeId==plan.NewItemTypeId&&p.Power==plan.Power)) {dialog.Close();Navigate("actions");}
                    else {newItemSummary.ForeColor=Gold;newItemSummary.Text=actionOutcome.Text;}
                };
                newItemSearch.TextChanged+=delegate {PopulateNewItems();};newItemType.SelectedIndexChanged+=delegate {RenderNewItem();};
                dialog.Controls.AddRange(new Control[]{title,intro,searchLabel,newItemSearch,newItemType,powerLabel,newItemPower,rarityLabel,newItemRarity,newItemImage,newItemSummary,notice,stage});
                BindLanguage(dialog);PopulateNewItems();
                try {dialog.ShowDialog(this);}finally {UnbindLanguage(dialog);newItemType=null;newItemSearch=null;newItemPower=null;newItemRarity=null;newItemImage=null;newItemSummary=null;}
            }
        }
        private void PopulateNewItems() {
            if(newItemType==null)return;
            var old=newItemType.SelectedItem as NewItemChoice;int oldId=old==null?0:Int(old.Row,"typeId",0);
            string query=newItemSearch.Text.Trim();newItemType.BeginUpdate();newItemType.Items.Clear();
            foreach(var row in creationCatalog.Where(r=>(Get(r,"nameDe")+" "+Get(r,"nameEn")+" "+Get(r,"internalName")).IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0)
                .OrderBy(r=>Get(r,ForgeLanguage.English?"nameEn":"nameDe"),StringComparer.CurrentCultureIgnoreCase)) {
                newItemType.Items.Add(new NewItemChoice {Row=row,Label=Get(row,ForgeLanguage.English?"nameEn":"nameDe")+" · "+T(Get(row,"category"))});
            }
            int selected=0;for(int i=0;i<newItemType.Items.Count;i++)if(Int(((NewItemChoice)newItemType.Items[i]).Row,"typeId",0)==oldId)selected=i;
            if(newItemType.Items.Count>0)newItemType.SelectedIndex=selected;newItemType.EndUpdate();RenderNewItem();
        }
        private void RenderNewItem() {
            var choice=newItemType.SelectedItem as NewItemChoice;newItemRarity.Items.Clear();
            if(choice==null){newItemImage.Image=missingIcon;newItemSummary.Text=T("Kein Item gefunden.");return;}
            bool unique=Int(choice.Row,"rarityId",0)==2;
            newItemRarity.Items.AddRange(unique?new object[]{T("Einzigartig")}:new object[]{T("Gewöhnlich"),T("Selten")});newItemRarity.SelectedIndex=0;newItemRarity.Enabled=!unique;
            newItemImage.Image=ItemImage(choice.Row);
            newItemSummary.Text=Get(choice.Row,ForgeLanguage.English?"nameEn":"nameDe")+"\n"+T(Get(choice.Row,"category"))+"\n"+T("Item-ID ")+Get(choice.Row,"typeId")+"\n"+T("Die gewählte Stärke entspricht dem angezeigten Itemwert, nicht deinem Charakterlevel.");
        }
        partial void OnLanguageChanged() {PopulateNewItems();}
        private sealed class NewItemChoice {public string Label {get;set;}public Dictionary<string,object> Row;}
    }
}
