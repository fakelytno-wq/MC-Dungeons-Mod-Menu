using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace EmeraldForgeDesktop {
    internal static class Program {
        [STAThread]
        private static void Main(string[] args) {
            if(args.Contains("--smoke-test-en"))ForgeLanguage.English=true;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new ForgeWindow(args.Contains("--smoke-test")||args.Contains("--smoke-test-en")));
        }
    }

    internal sealed partial class ForgeWindow : Form {
        private static readonly Color Bg=Color.FromArgb(11,17,14), PanelBg=Color.FromArgb(18,28,21),
            Border=Color.FromArgb(42,59,46), Green=Color.FromArgb(166,242,108),
            TextColor=Color.FromArgb(232,240,229), Muted=Color.FromArgb(144,165,146), Gold=Color.FromArgb(226,188,109);
        private readonly bool smoke;
        private readonly JavaScriptSerializer json=new JavaScriptSerializer {MaxJsonLength=8000000};
        private readonly Dictionary<string,Image> imageCache=new Dictionary<string,Image>(StringComparer.OrdinalIgnoreCase);
        private readonly List<Dictionary<string,object>> items=new List<Dictionary<string,object>>();
        private readonly List<ForgePlan> plans=new List<ForgePlan>();
        private string queueSessionToken;
        private bool applying;
        private Dictionary<string,object> latest;
        private bool loading, populating;
        private readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer {Interval=10000};
        private Panel livePage, actionPage, detailPanel;
        private Label status, emeralds, gold, itemCount, capacity, meta, warning, detailName, detailDescription, detailPower, detailRaw, detailNotice, selectionSummary;
        private Label modeTag;
        private PictureBox detailImage;
        private FlowLayoutPanel detailEnchantments;
        private TextBox search;
        private ComboBox category, rarity, actionItem, actionEnchant, actionGroup;
        private Label actionNote, actionOutcome;
        private Button addEnchantButton, applyButton, addEmeraldButton, addGoldButton, removePlanButton;
        private NumericUpDown currencyAmount, enchantLevel;
        private DataGridView inventory;
        private CheckBox autoRefresh;
        private Button refreshButton, liveNavigation, actionsNavigation;
        private ListBox planList;
        private readonly Image missingIcon;
        private string currentPage="live";
        private int displayedItems;
        private string lastError;

        public ForgeWindow(bool smokeMode) {
            smoke=smokeMode;
            Text="Emerald Forge · Dungeons-Werkbank";
            BackColor=Bg; ForeColor=TextColor; Font=new Font("Segoe UI",10);
            MinimumSize=new Size(1130,760); Size=new Size(1510,960); StartPosition=FormStartPosition.CenterScreen;
            AutoScaleMode=AutoScaleMode.Dpi;
            if(smoke) {ShowInTaskbar=false;Opacity=0;}
            missingIcon=MakeMissingIcon();
            BuildWindow();
            BuildItemCreationPage();
            InitializeLanguage();
            timer.Tick+=async delegate {if(autoRefresh.Checked && WindowState!=FormWindowState.Minimized)await RefreshLive();};
            Shown+=async delegate {
                await RefreshLive();
                if(smoke) {SaveSmokeResult();Close();} else timer.Start();
            };
            FormClosed+=delegate {timer.Stop();timer.Dispose();foreach(Image image in imageCache.Values)image.Dispose();missingIcon.Dispose();};
        }
        protected override bool ShowWithoutActivation {get{return smoke;}}

        private static Label L(string text,int size,Color color,FontStyle style) {
            return new Label {Text=text,AutoSize=false,ForeColor=color,Font=new Font("Segoe UI",size,style),BackColor=Color.Transparent};
        }
        private static Label L(string text,int size,Color color) {return L(text,size,color,FontStyle.Regular);}
        private static Button B(string text,bool primary) {
            Button button=new Button {Text=text,FlatStyle=FlatStyle.Flat,BackColor=primary?Green:PanelBg,
                ForeColor=primary?Bg:TextColor,Font=new Font("Segoe UI",10,primary?FontStyle.Bold:FontStyle.Regular),
                Cursor=Cursors.Hand,Height=39,AutoSize=false,UseVisualStyleBackColor=false};
            button.FlatAppearance.BorderColor=primary?Green:Border;button.FlatAppearance.BorderSize=1;
            button.FlatAppearance.MouseOverBackColor=primary?Color.FromArgb(187,255,140):Color.FromArgb(34,51,37);
            return button;
        }
        private static ComboBox Combo() {
            return new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,
                BackColor=Color.FromArgb(12,21,15),ForeColor=TextColor,Height=33,Font=new Font("Segoe UI",10)};
        }
        private static Panel Card() {return new BorderedPanel {BackColor=PanelBg,Padding=new Padding(20)};}
        private static Control Field(string title,Control input,int width) {
            Panel holder=new Panel {Width=width,Height=67,BackColor=Color.Transparent,Margin=new Padding(0,0,15,0)};
            Label label=L(title,9,Muted);label.SetBounds(0,0,width,23);input.SetBounds(0,26,width,32);holder.Controls.Add(label);holder.Controls.Add(input);return holder;
        }

        private void BuildWindow() {
            Panel sidebar=new Panel {Dock=DockStyle.Left,Width=222,BackColor=Color.FromArgb(14,22,17),Padding=new Padding(21,27,21,20)};
            Label brand=L("EMERALD\nFORGE",22,TextColor,FontStyle.Bold);brand.SetBounds(25,30,185,78);
            Label subtitle=L("DUNGEONS WORKBENCH",8,Muted);subtitle.SetBounds(28,114,185,20);
            Label tools=L("WERKZEUGE",8,Muted);tools.SetBounds(28,180,180,22);
            liveNavigation=B("◈  Live-Übersicht",false);liveNavigation.SetBounds(19,216,184,47);liveNavigation.TextAlign=ContentAlignment.MiddleLeft;
            actionsNavigation=B("⚒  Aktionen vorbereiten",false);actionsNavigation.SetBounds(19,275,184,47);actionsNavigation.TextAlign=ContentAlignment.MiddleLeft;
            liveNavigation.Click+=delegate {Navigate("live");};actionsNavigation.Click+=delegate {Navigate("actions");};
            Label local=L("●  LIVE-ANSICHT NUR LESEND",8,Green);local.Dock=DockStyle.Bottom;local.Height=40;
            Label version=L("WINDOWS-APP  ·  EMERALD FORGE",8,Muted);version.Dock=DockStyle.Bottom;version.Height=24;
            sidebar.Controls.AddRange(new Control[]{brand,subtitle,tools,liveNavigation,actionsNavigation,local,version});

            Panel main=new Panel {Dock=DockStyle.Fill,Padding=new Padding(29,20,29,20),BackColor=Bg};
            Panel top=new Panel {Dock=DockStyle.Top,Height=49};
            Label topline=L("DEIN HELD. DEIN ÜBERBLICK.",9,Muted);topline.Dock=DockStyle.Fill;
            modeTag=L("◉  LIVE-ANSICHT NUR LESEND",9,Green);modeTag.TextAlign=ContentAlignment.TopRight;modeTag.Dock=DockStyle.Right;modeTag.Width=330;
            top.Controls.Add(topline);top.Controls.Add(modeTag);
            Panel pages=new Panel {Dock=DockStyle.Fill};
            livePage=new Panel {Dock=DockStyle.Fill};actionPage=new Panel {Dock=DockStyle.Fill,Visible=false};
            BuildLivePage();BuildActionPage();pages.Controls.Add(livePage);pages.Controls.Add(actionPage);
            main.Controls.Add(pages);main.Controls.Add(top);Controls.Add(main);Controls.Add(sidebar);
            Navigate("live");
        }

        private void BuildLivePage() {
            TableLayoutPanel layout=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=1,RowCount=6,BackColor=Bg,Margin=Padding.Empty,Padding=Padding.Empty};
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,109));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,46));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,120));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,54));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,26));
            Panel hero=new Panel {Dock=DockStyle.Fill};Label eyebrow=L("AUS DEINEM LAUFENDEN SPIEL",8,Green);eyebrow.SetBounds(0,1,700,22);
            Label heading=L("Dein Loot. Live im Blick.",29,TextColor,FontStyle.Bold);heading.SetBounds(0,25,1000,49);
            Label intro=L("Smaragde, Ausrüstung und Verzauberungen. Änderungen nur nach deinem Klick auf Anwenden.",10,Muted);intro.SetBounds(1,79,1000,25);
            hero.Controls.AddRange(new Control[]{eyebrow,heading,intro});layout.Controls.Add(hero,0,0);

            Panel toolbar=new Panel {Dock=DockStyle.Fill};status=L("Verbindung wird hergestellt …",10,Muted);status.Dock=DockStyle.Fill;status.Padding=new Padding(0,10,0,0);
            refreshButton=B("↻  Jetzt aktualisieren",false);refreshButton.Dock=DockStyle.Right;refreshButton.Width=190;refreshButton.Click+=async delegate {await RefreshLive();};
            autoRefresh=new CheckBox {Text="Alle 10 Sekunden",Checked=true,ForeColor=Muted,BackColor=Bg,Dock=DockStyle.Right,Width=170};
            toolbar.Controls.Add(status);toolbar.Controls.Add(autoRefresh);toolbar.Controls.Add(refreshButton);layout.Controls.Add(toolbar,0,1);

            TableLayoutPanel stats=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=3,RowCount=1,Margin=new Padding(0,7,0,0),BackColor=Bg};
            stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,40));stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,30));stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,30));
            emeralds=AddStat(stats,0,"DEINE SMARAGDE",Green);gold=AddStat(stats,1,"GOLD",Gold);itemCount=AddStat(stats,2,"BELEGTE SLOTS",TextColor);
            capacity=L("Inventar und Ausrüstung",8,Muted);capacity.Dock=DockStyle.Bottom;capacity.Height=20;itemCount.Parent.Controls.Add(capacity);
            layout.Controls.Add(stats,0,2);
            Panel metadata=new Panel {Dock=DockStyle.Fill};meta=L("Noch keine Daten gelesen.",8,Muted);meta.Dock=DockStyle.Top;meta.Height=22;
            warning=L("",9,Gold);warning.Dock=DockStyle.Fill;metadata.Controls.Add(warning);metadata.Controls.Add(meta);layout.Controls.Add(metadata,0,3);

            SplitContainer split=new SplitContainer {Size=new Size(1170,500),SplitterDistance=815,Dock=DockStyle.Fill,BackColor=Bg,SplitterWidth=13,FixedPanel=FixedPanel.Panel2,Panel1MinSize=400,Panel2MinSize=290};
            BuildInventory(split.Panel1);BuildDetails(split.Panel2);layout.Controls.Add(split,0,4);
            Label footer=L("LIVE-AKTUALISIERUNG NUR LESEND · MANUELLE ÄNDERUNGEN AUSSCHLIESSLICH ÜBER ANWENDEN",8,Muted);footer.Dock=DockStyle.Fill;footer.Padding=new Padding(0,8,0,0);layout.Controls.Add(footer,0,5);
            livePage.Controls.Add(layout);
        }

        private Label AddStat(TableLayoutPanel stats,int column,string title,Color color) {
            Panel card=Card();card.Dock=DockStyle.Fill;card.Margin=new Padding(column==0?0:8,0,column==2?0:8,0);card.Padding=new Padding(19,12,19,10);
            Label label=L(title,8,Muted);label.Dock=DockStyle.Top;label.Height=22;
            Label value=L("—",29,color,FontStyle.Bold);value.Dock=DockStyle.Fill;
            card.Controls.Add(value);card.Controls.Add(label);stats.Controls.Add(card,column,0);return value;
        }

        private void BuildInventory(Control parent) {
            Panel card=Card();card.Dock=DockStyle.Fill;card.Padding=new Padding(14);
            Panel title=new Panel {Dock=DockStyle.Top,Height=34};Label label=L("Dein echtes Inventar",13,TextColor,FontStyle.Bold);label.Dock=DockStyle.Fill;title.Controls.Add(label);
            FlowLayoutPanel filters=new FlowLayoutPanel {Dock=DockStyle.Top,Height=79,WrapContents=false,BackColor=PanelBg};
            search=new TextBox {BackColor=Color.FromArgb(12,21,15),ForeColor=TextColor,BorderStyle=BorderStyle.FixedSingle};
            category=Combo();category.Items.AddRange(new object[]{"Alle Kategorien","Nahkampf","Fernkampf","Rüstung","Artefakt / Verbrauchsitem","Unbekannt"});category.SelectedIndex=0;
            rarity=Combo();rarity.Items.AddRange(new object[]{"Alle Seltenheiten","Gewöhnlich","Selten","Einzigartig"});rarity.SelectedIndex=0;
            Control searchField=Field("Item suchen",search,205),categoryField=Field("Kategorie",category,170),rarityField=Field("Seltenheit",rarity,145);
            filters.Controls.Add(searchField);filters.Controls.Add(categoryField);filters.Controls.Add(rarityField);
            filters.SizeChanged+=delegate {
                int available=Math.Max(255,filters.ClientSize.Width-34);
                searchField.Width=(int)(available*.39);categoryField.Width=(int)(available*.34);rarityField.Width=available-searchField.Width-categoryField.Width;
                foreach(Control field in new Control[]{searchField,categoryField,rarityField})foreach(Control child in field.Controls)child.Width=field.Width;
            };
            search.TextChanged+=delegate {RenderInventory();};category.SelectedIndexChanged+=delegate {RenderInventory();};rarity.SelectedIndexChanged+=delegate {RenderInventory();};
            inventory=new DataGridView {Dock=DockStyle.Fill,BackgroundColor=Color.FromArgb(12,20,15),BorderStyle=BorderStyle.None,
                ReadOnly=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,AllowUserToResizeRows=false,MultiSelect=false,
                SelectionMode=DataGridViewSelectionMode.FullRowSelect,RowHeadersVisible=false,AutoGenerateColumns=false,
                EnableHeadersVisualStyles=false,GridColor=Border,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill};
            inventory.DefaultCellStyle=new DataGridViewCellStyle {BackColor=Color.FromArgb(13,23,16),ForeColor=TextColor,SelectionBackColor=Color.FromArgb(45,69,34),SelectionForeColor=TextColor,Padding=new Padding(7),Font=new Font("Segoe UI",10)};
            inventory.AlternatingRowsDefaultCellStyle.BackColor=Color.FromArgb(17,28,20);
            inventory.ColumnHeadersDefaultCellStyle=new DataGridViewCellStyle {BackColor=PanelBg,ForeColor=Muted,Padding=new Padding(7),Font=new Font("Segoe UI",9)};
            inventory.ColumnHeadersHeight=37;inventory.RowTemplate.Height=72;
            inventory.Columns.Add(new DataGridViewImageColumn {Name="Bild",HeaderText="",Width=65,AutoSizeMode=DataGridViewAutoSizeColumnMode.None,ImageLayout=DataGridViewImageCellLayout.Zoom});
            inventory.Columns.Add(new DataGridViewTextBoxColumn {Name="Item",HeaderText="ITEM",FillWeight=54,DefaultCellStyle=new DataGridViewCellStyle {WrapMode=DataGridViewTriState.True}});
            inventory.Columns.Add(new DataGridViewTextBoxColumn {Name="Staerke",HeaderText="STÄRKE",FillWeight=17});
            inventory.Columns.Add(new DataGridViewTextBoxColumn {Name="Seltenheit",HeaderText="SELTENHEIT",FillWeight=27});
            inventory.Columns.Add(new DataGridViewTextBoxColumn {Name="Slot",HeaderText="BEREICH",Width=135,AutoSizeMode=DataGridViewAutoSizeColumnMode.None,DefaultCellStyle=new DataGridViewCellStyle {WrapMode=DataGridViewTriState.True}});
            inventory.SelectionChanged+=delegate {if(!populating)RenderSelection();};
            card.Controls.Add(inventory);card.Controls.Add(filters);card.Controls.Add(title);parent.Controls.Add(card);
        }

        private void BuildDetails(Control parent) {
            detailPanel=Card();detailPanel.Dock=DockStyle.Fill;detailPanel.AutoScroll=true;detailPanel.Padding=new Padding(18);
            TableLayoutPanel body=new TableLayoutPanel {Dock=DockStyle.Top,AutoSize=true,ColumnCount=1,Padding=Padding.Empty,Margin=Padding.Empty};
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            detailImage=new PictureBox {SizeMode=PictureBoxSizeMode.Zoom,Height=132,Dock=DockStyle.Top,Image=missingIcon,Margin=new Padding(0,0,0,10),BackColor=Color.FromArgb(12,21,15)};
            detailName=L("Wähle ein Item",18,TextColor,FontStyle.Bold);detailName.AutoSize=true;detailName.MaximumSize=new Size(380,0);detailName.Dock=DockStyle.Top;detailName.Margin=new Padding(0,0,0,10);
            detailDescription=L("Die gelesenen Details erscheinen hier.",10,Muted);detailDescription.AutoSize=true;detailDescription.MaximumSize=new Size(380,0);detailDescription.Dock=DockStyle.Top;detailDescription.Margin=new Padding(0,0,0,14);
            detailPower=L("Stärke —",19,Green,FontStyle.Bold);detailPower.Height=37;detailPower.Dock=DockStyle.Top;
            detailRaw=L("",8,Muted);detailRaw.AutoSize=true;detailRaw.Dock=DockStyle.Top;detailRaw.Margin=new Padding(0,0,0,14);
            Label enchantHeading=L("VERZAUBERUNGEN",9,Muted,FontStyle.Bold);enchantHeading.Height=25;enchantHeading.Dock=DockStyle.Top;
            detailEnchantments=new FlowLayoutPanel {Dock=DockStyle.Top,AutoSize=true,FlowDirection=FlowDirection.TopDown,WrapContents=false,Margin=Padding.Empty};
            detailNotice=L("",8,Gold);detailNotice.AutoSize=true;detailNotice.MaximumSize=new Size(380,0);detailNotice.Dock=DockStyle.Top;detailNotice.Margin=new Padding(0,14,0,10);
            Button prepare=B("⚒  Aktion für dieses Item vorbereiten",false);prepare.Height=43;prepare.Dock=DockStyle.Top;prepare.Margin=new Padding(0,14,0,0);
            prepare.Click+=delegate {Dictionary<string,object> selected=SelectedItem();Navigate("actions");if(selected!=null)SelectActionItem(Int(selected,"slot",-1));};
            foreach(Control c in new Control[]{detailImage,detailName,detailDescription,detailPower,detailRaw,enchantHeading,detailEnchantments,detailNotice,prepare})body.Controls.Add(c);
            body.SizeChanged+=delegate {int width=Math.Max(230,body.ClientSize.Width);detailName.MaximumSize=new Size(width,0);detailDescription.MaximumSize=new Size(width,0);detailNotice.MaximumSize=new Size(width,0);};
            detailPanel.Controls.Add(body);parent.Controls.Add(detailPanel);
        }

        private void BuildActionPage() {
            TableLayoutPanel layout=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=1,RowCount=5};
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,100));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,62));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,262));layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,57));
            Panel hero=new Panel {Dock=DockStyle.Fill};Label eyebrow=L("DEINE AKTIONEN · NUR NACH MANUELLEM ANWENDEN",8,Green);eyebrow.SetBounds(0,0,1000,23);
            Label title=L("Dein nächster Build.",29,TextColor,FontStyle.Bold);title.SetBounds(0,27,1000,55);hero.Controls.AddRange(new Control[]{eyebrow,title});layout.Controls.Add(hero,0,0);
            Label notice=L("Vormerken ändert noch nichts. Erst Anwenden verändert Spielwerte; Dungeons kann sie automatisch speichern. Verzauberungen ggf. einmal aus- und wieder anlegen.",10,Gold);notice.Dock=DockStyle.Fill;notice.Padding=new Padding(10);notice.BackColor=Color.FromArgb(37,34,21);layout.Controls.Add(notice,0,1);
            TableLayoutPanel tools=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=new Padding(0,14,0,14)};
            tools.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,55));tools.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,45));
            Panel enchantCard=Card();enchantCard.Dock=DockStyle.Fill;enchantCard.Margin=new Padding(0,0,9,0);
            Label enchantTitle=L("Item + Verzauberung",13,TextColor,FontStyle.Bold);enchantTitle.SetBounds(18,14,500,28);
            actionItem=Combo();actionItem.Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top;actionItem.SetBounds(18,49,460,31);actionItem.DisplayMember="Label";
            actionEnchant=Combo();actionEnchant.Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top;actionEnchant.SetBounds(18,91,460,31);actionEnchant.DisplayMember="Label";
            actionItem.SelectedIndexChanged+=delegate {PopulateEnchantChoices();};
            actionGroup=Combo();actionGroup.Items.AddRange(new object[]{"Platz 1","Platz 2","Platz 3"});actionGroup.SelectedIndex=0;actionGroup.SetBounds(18,133,145,30);
            Label levelLabel=L("STUFE",8,Muted);levelLabel.SetBounds(179,139,60,25);
            enchantLevel=new NumericUpDown {Minimum=1,Maximum=3,Value=3,BackColor=Bg,ForeColor=TextColor,BorderStyle=BorderStyle.FixedSingle};enchantLevel.SetBounds(239,133,65,31);
            actionNote=L("Wähle ein gelesenes Item und einen regulären Verzauberungsplatz.",8,Muted);actionNote.SetBounds(18,169,460,20);
            addEnchantButton=B("＋  Verzauberung vormerken",true);addEnchantButton.SetBounds(18,193,460,35);addEnchantButton.Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top;
            addEnchantButton.Click+=delegate {
                ItemChoice item=actionItem.SelectedItem as ItemChoice;EnchantmentChoice enchant=actionEnchant.SelectedItem as EnchantmentChoice;
                if(item==null || enchant==null || actionGroup.SelectedIndex<0 || !item.CanEdit || string.IsNullOrEmpty(item.ItemToken)){SetActionMessage("Kein eindeutig bearbeitbares Item mit passender Verzauberung gewählt.",false);return;}
                int group=actionGroup.SelectedIndex+1;
                AddPlan(new ForgePlan {Kind="enchantment",ItemToken=item.ItemToken,EnchantmentTypeId=enchant.TypeId,Level=(int)enchantLevel.Value,Group=group,
                    Label=item.Label+" → "+enchant.Label+" "+enchantLevel.Value+" · Platz "+group});
            };
            enchantCard.Controls.AddRange(new Control[]{enchantTitle,actionItem,actionEnchant,actionGroup,levelLabel,enchantLevel,actionNote,addEnchantButton});
            Panel currencyCard=Card();currencyCard.Dock=DockStyle.Fill;currencyCard.Margin=new Padding(9,0,0,0);
            Label currencyTitle=L("Smaragd- und Gold-Boost",13,TextColor,FontStyle.Bold);currencyTitle.SetBounds(18,14,420,28);
            Label amount=L("BETRAG VORMERKEN",8,Muted);amount.SetBounds(18,51,350,21);
            currencyAmount=new NumericUpDown {Minimum=1,Maximum=1000000000,Value=500,ThousandsSeparator=true,BackColor=Bg,ForeColor=TextColor,BorderStyle=BorderStyle.FixedSingle};currencyAmount.SetBounds(18,79,380,33);currencyAmount.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
            Label amountNote=L("Der Betrag wird addiert, erst wenn du unten auf Anwenden klickst.",9,Muted);amountNote.SetBounds(18,128,380,51);amountNote.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
            addEmeraldButton=B("＋  Smaragde vormerken",true);addEmeraldButton.SetBounds(18,193,200,35);addEmeraldButton.Anchor=AnchorStyles.Top|AnchorStyles.Left;
            addGoldButton=B("＋  Gold vormerken",false);addGoldButton.SetBounds(229,193,160,35);addGoldButton.Anchor=AnchorStyles.Top|AnchorStyles.Right;
            addEmeraldButton.Click+=delegate {AddPlan(new ForgePlan {Kind="emeralds",Amount=(long)currencyAmount.Value,Label="+"+currencyAmount.Value.ToString("N0",ForgeLanguage.Culture)+" Smaragde"});};
            addGoldButton.Click+=delegate {AddPlan(new ForgePlan {Kind="gold",Amount=(long)currencyAmount.Value,Label="+"+currencyAmount.Value.ToString("N0",ForgeLanguage.Culture)+" Gold"});};
            currencyCard.Controls.AddRange(new Control[]{currencyTitle,amount,currencyAmount,amountNote,addEmeraldButton,addGoldButton});tools.Controls.Add(enchantCard,0,0);tools.Controls.Add(currencyCard,1,0);layout.Controls.Add(tools,0,2);
            enchantCard.SizeChanged+=delegate {
                int width=Math.Max(200,enchantCard.ClientSize.Width-36);
                enchantTitle.Width=width;actionItem.Width=width;actionEnchant.Width=width;addEnchantButton.Width=width;actionNote.Width=width;
            };
            currencyCard.SizeChanged+=delegate {
                int width=Math.Max(200,currencyCard.ClientSize.Width-36);
                currencyTitle.Width=width;currencyAmount.Width=width;amountNote.Width=width;
                int buttonWidth=(width-12)/2;addEmeraldButton.Width=buttonWidth;addGoldButton.Left=18+buttonWidth+12;addGoldButton.Width=buttonWidth;
            };
            Panel queue=Card();queue.Dock=DockStyle.Fill;Label queueTitle=L("Deine vorgemerkten Aktionen",13,TextColor,FontStyle.Bold);queueTitle.Dock=DockStyle.Top;queueTitle.Height=35;
            planList=new ListBox {Dock=DockStyle.Fill,BackColor=Color.FromArgb(12,21,15),ForeColor=TextColor,BorderStyle=BorderStyle.None,IntegralHeight=false,ItemHeight=30};
            selectionSummary=L("Noch keine Aktionen. Vormerken allein ändert keine Spielwerte.",9,Muted);selectionSummary.Dock=DockStyle.Bottom;selectionSummary.Height=27;
            actionOutcome=L("",9,Muted);actionOutcome.Dock=DockStyle.Bottom;actionOutcome.Height=44;
            removePlanButton=B("Ausgewählte Aktion entfernen",false);removePlanButton.Dock=DockStyle.Bottom;removePlanButton.Height=36;
            removePlanButton.Click+=delegate {if(applying)return;int index=planList.SelectedIndex;if(index<0)return;plans.RemoveAt(index);if(plans.Count==0)queueSessionToken=null;RenderPlans();};
            queue.Controls.Add(planList);queue.Controls.Add(removePlanButton);queue.Controls.Add(selectionSummary);queue.Controls.Add(actionOutcome);queue.Controls.Add(queueTitle);layout.Controls.Add(queue,0,3);
            applyButton=B("Am Spiel anwenden",true);applyButton.Enabled=false;applyButton.Dock=DockStyle.Fill;applyButton.Margin=new Padding(0,13,0,0);
            applyButton.Click+=ApplyFromManualClick;
            layout.Controls.Add(applyButton,0,4);actionPage.Controls.Add(layout);
        }

        private void Navigate(string page) {
            currentPage=page;livePage.Visible=page=="live";actionPage.Visible=page=="actions";
            liveNavigation.BackColor=page=="live"?Color.FromArgb(34,52,29):PanelBg;liveNavigation.ForeColor=page=="live"?Green:Muted;
            actionsNavigation.BackColor=page=="actions"?Color.FromArgb(34,52,29):PanelBg;actionsNavigation.ForeColor=page=="actions"?Green:Muted;
            modeTag.Text=page=="live"?"◉  LIVE-ANSICHT NUR LESEND":smoke?"◉  TESTMODUS · ANWENDEN GESPERRT":"◉  ÄNDERUNG NUR NACH ANWENDEN";
        }
        private void SetActionMessage(string message,bool success) {if(actionOutcome==null)return;actionOutcome.Text=message;actionOutcome.ForeColor=success?Green:Gold;}
        private void AddPlan(ForgePlan plan) {
            if(applying || loading){SetActionMessage("Bitte den laufenden Lese- oder Anwendeschritt abwarten.",false);return;}
            string session=Get(latest,"sessionToken");
            if(session.Length==0){SetActionMessage("Keine gültige Spielsitzung. Bitte die Live-Daten aktualisieren.",false);return;}
            if(plans.Count>0 && queueSessionToken!=session){plans.Clear();queueSessionToken=null;RenderPlans();SetActionMessage("Die Sitzung hat gewechselt. Alte Aktionen wurden verworfen.",false);}
            try {
                ForgePlan[] preview=plans.Select(ClonePlan).Concat(new[]{ClonePlan(plan)}).ToArray();
                Dictionary<string,object> check=json.DeserializeObject(ForgeActions.PreviewJson(session,preview)) as Dictionary<string,object>;
                if(check==null || !Bool(check,"success",false)){SetActionMessage(check==null?"Vorschau konnte nicht geprüft werden.":Get(check,"message","Aktion ist nicht zulässig."),false);return;}
                queueSessionToken=session;plans.Add(ClonePlan(plan));RenderPlans();SetActionMessage("Aktion vorgemerkt. Noch nichts am Spiel angewendet.",true);
            } catch(Exception error){SetActionMessage("Vormerken fehlgeschlagen: "+error.Message,false);}
        }
        private void RenderPlans() {
            int selectedPlan=planList.SelectedIndex;
            planList.Items.Clear();foreach(ForgePlan plan in plans)planList.Items.Add(LocalizedPlanLabel(plan));
            if(selectedPlan>=0 && selectedPlan<planList.Items.Count)planList.SelectedIndex=selectedPlan;
            selectionSummary.Text=plans.Count+" vorgemerkte Aktionen · gebunden an die gelesene Sitzung";UpdateApplyState();
        }
        private bool QueueMatchesSession() {
            return latest!=null && !string.IsNullOrEmpty(queueSessionToken) && queueSessionToken==Get(latest,"sessionToken") && plans.Count>0;
        }
        private void UpdateApplyState() {
            if(applyButton==null)return;
            applyButton.Enabled=!smoke && !loading && !applying && QueueMatchesSession();
            applyButton.Text=smoke?"Am Spiel anwenden — im Testmodus gesperrt":applying?"Wird angewendet …":"Am Spiel anwenden";
            if(removePlanButton!=null)removePlanButton.Enabled=!applying && plans.Count>0;
            if(addEmeraldButton!=null)addEmeraldButton.Enabled=!applying && !loading && latest!=null;
            if(addGoldButton!=null)addGoldButton.Enabled=!applying && !loading && latest!=null;
            if(addEnchantButton!=null)addEnchantButton.Enabled=!applying && !loading && actionEnchant.Items.Count>0 && actionItem.SelectedItem is ItemChoice && ((ItemChoice)actionItem.SelectedItem).CanEdit;
        }
        private static ForgePlan ClonePlan(ForgePlan source) {return new ForgePlan {Kind=source.Kind,Label=source.Label,ItemToken=source.ItemToken,Amount=source.Amount,EnchantmentTypeId=source.EnchantmentTypeId,Level=source.Level,Group=source.Group,NewItemTypeId=source.NewItemTypeId,Power=source.Power,Rarity=source.Rarity};}
        private void ValidateQueuedTargets() {
            if(plans.Count==0)return;
            string session=Get(latest,"sessionToken");
            bool missingItem=plans.Any(plan=>plan.Kind=="enchantment" && !items.Any(item=>Get(item,"itemToken")==plan.ItemToken));
            if(session!=queueSessionToken || missingItem) {
                plans.Clear();queueSessionToken=null;RenderPlans();
                SetActionMessage(missingItem?"Ein vorgemerktes Item wurde gewechselt. Die Warteschlange wurde verworfen.":"Prozess oder Charakter gewechselt. Die Warteschlange wurde verworfen.",false);
            }
        }

        // This is the only UI path that invokes the writer. It is connected solely
        // to the real Apply button's Click event, never to refresh, timers or tests.
        private async void ApplyFromManualClick(object sender,EventArgs args) {
            if(smoke || applying || loading || !QueueMatchesSession())return;
            string session=queueSessionToken;ForgePlan[] queue=plans.Select(ClonePlan).ToArray();
            bool refreshAfter=false;
            applying=true;timer.Stop();refreshButton.Enabled=false;UpdateApplyState();SetActionMessage("Vorgemerkte Aktionen werden einmalig geprüft und angewendet …",true);
            try {
                string response=await Task.Run(()=>ForgeActions.ApplyJson(session,queue));
                if(IsDisposed || Disposing)return;
                Dictionary<string,object> result=json.DeserializeObject(response) as Dictionary<string,object>;
                if(result==null)throw new InvalidOperationException("Ungültige Antwort; Ergebnis ist unbekannt.");
                bool success=Bool(result,"success",false),partial=Bool(result,"partial",false),writeAttempted=Bool(result,"writeAttempted",false);int count=Int(result,"appliedCount",0);
                string message=Get(result,"message",success?"Aktionen angewendet.":"Aktionen nicht angewendet.");
                if(success) {plans.Clear();queueSessionToken=null;RenderPlans();SetActionMessage(message,true);refreshAfter=true;}
                else if(partial || count>0 || writeAttempted) {
                    plans.Clear();queueSessionToken=null;RenderPlans();
                    string prefix=count>0?"TEILWEISE ANGEWENDET ("+count+" bestätigt). ":"SCHREIBVERSUCH NICHT BESTÄTIGT. ";
                    SetActionMessage(prefix+message+" Keine Wiederholung; Warteschlange verworfen. Aktionen neu vormerken.",false);refreshAfter=true;
                }
                else SetActionMessage("Nicht angewendet: "+message+" Keine automatische Wiederholung.",false);
            } catch(Exception error) {
                if(IsDisposed || Disposing)return;
                plans.Clear();queueSessionToken=null;RenderPlans();
                SetActionMessage("Ergebnis unbekannt: "+error.Message+" Keine Wiederholung; Warteschlange verworfen. Bestände neu prüfen.",false);refreshAfter=true;
            } finally {
                applying=false;
                if(!IsDisposed){refreshButton.Enabled=!loading;UpdateApplyState();if(!smoke)timer.Start();}
            }
            if(refreshAfter && !IsDisposed)await RefreshLive();
        }
        private async Task RefreshLive() {
            if(loading || applying || IsDisposed)return;
            loading=true;refreshButton.Enabled=false;UpdateApplyState();status.ForeColor=Muted;status.Text="Lese laufendes Dungeons …";
            try {
                string text=await Task.Run(()=>ForgeReader.ReadJson());
                if(IsDisposed || Disposing)return;
                Dictionary<string,object> data=json.DeserializeObject(text) as Dictionary<string,object>;
                if(data==null || Get(data,"status")!="ready")throw new InvalidOperationException(data==null?"Ungültige Reader-Antwort.":Get(data,"message","Spiel ist gerade nicht lesbar."));
                latest=data;lastError=null;items.Clear();items.AddRange(Rows(Value(data,"items")));
                ValidateQueuedTargets();
                emeralds.Text=Money(Value(data,"emeralds"));gold.Text=Money(Value(data,"gold"));itemCount.Text=items.Count.ToString(ForgeLanguage.Culture);
                capacity.Text=Int(data,"inventorySlots",items.Count)+" Slots · "+Int(data,"emptySlots",0)+" leer";
                status.Text="●  Verbunden · Live-Daten gelesen";status.ForeColor=Green;
                DateTime stamp;string time=DateTime.TryParse(Get(data,"checkedAt"),out stamp)?stamp.ToLocalTime().ToString("HH:mm:ss"):"gerade eben";
                meta.Text="Minecraft Dungeons "+Get(data,"version","1.17.0.0")+" · gelesen um "+time+" · nur lesen";
                warning.Text=JoinWarnings(Value(data,"warnings"));
                RenderInventory();PopulateActions();
            } catch(Exception error) {
                if(IsDisposed || Disposing)return;
                latest=null;lastError=error.Message;items.Clear();inventory.Rows.Clear();displayedItems=0;
                emeralds.Text=gold.Text=itemCount.Text="—";capacity.Text="Inventar und Ausrüstung";
                status.Text="Nicht lesbar · "+error.Message;status.ForeColor=Gold;meta.Text="Keine aktuellen Werte verfügbar. Die Live-Ansicht führt keine Änderungen aus.";warning.Text="";
                ClearSelection();PopulateActions();
            } finally {loading=false;if(!IsDisposed){refreshButton.Enabled=!applying;UpdateApplyState();}}
        }

        private void RenderInventory() {
            if(inventory==null || populating)return;
            int previous=-1;Dictionary<string,object> selected=SelectedItem();if(selected!=null)previous=Int(selected,"slot",-1);
            string query=search.Text.Trim();string filterCategory=category.SelectedIndex>0?CategoryKeys[category.SelectedIndex]:"",filterRarity=rarity.SelectedIndex>0?RarityKeys[rarity.SelectedIndex]:"";
            populating=true;inventory.SuspendLayout();inventory.Rows.Clear();
            foreach(Dictionary<string,object> item in items) {
                string name=ItemName(item),kind=Get(item,"category"),rare=Get(item,"rarity"),haystack=name+" "+Get(item,"name")+" "+Get(item,"typeId")+" "+Get(item,"slot");
                if(query.Length>0 && haystack.IndexOf(query,StringComparison.CurrentCultureIgnoreCase)<0)continue;
                if(filterCategory.Length>0 && kind!=filterCategory)continue;if(filterRarity.Length>0 && rare!=filterRarity)continue;
                int index=inventory.Rows.Add(ItemImage(item),name,Power(item),T(rare),T(Get(item,"slotLabel",Get(item,"slot"))));inventory.Rows[index].Tag=item;
                if(Int(item,"rarityId",0)==2)inventory.Rows[index].Cells["Seltenheit"].Style.ForeColor=Gold;
                if(Int(item,"slot",-2)==previous){inventory.Rows[index].Selected=true;inventory.CurrentCell=inventory.Rows[index].Cells["Item"];}
            }
            displayedItems=inventory.Rows.Count;inventory.ResumeLayout();populating=false;
            if(inventory.Rows.Count>0 && inventory.SelectedRows.Count==0)inventory.Rows[0].Selected=true;
            RenderSelection();
        }
        private Dictionary<string,object> SelectedItem() {
            if(inventory==null || inventory.SelectedRows.Count==0)return null;
            return inventory.SelectedRows[0].Tag as Dictionary<string,object>;
        }
        private void ClearSelection() {
            detailName.Text="Kein Item ausgewählt";detailDescription.Text="Wähle ein Item aus dem gelesenen Inventar.";detailImage.Image=missingIcon;
            detailPower.Text="Stärke —";detailRaw.Text="";detailNotice.Text="";detailEnchantments.Controls.Clear();
        }
        private void RenderSelection() {
            Dictionary<string,object> item=SelectedItem();if(item==null){ClearSelection();return;}
            detailName.Text=ItemName(item);detailDescription.Text=Description(item);
            if(detailDescription.Text.Trim().Length==0)detailDescription.Text="Keine geprüfte Beschreibung verfügbar.";
            detailImage.Image=ItemImage(item);detailPower.Text="Stärke "+Power(item);
            detailRaw.Text=Get(item,"rarity")+" · "+Get(item,"slotLabel","Slot "+Get(item,"slot"))+"\nRohwert "+Get(item,"powerRaw")+" · Item-ID "+Get(item,"typeId");
            detailNotice.Text=detailImage.Image==missingIcon?"Kein geprüftes Originalbild für dieses Item verfügbar.":"Originalbild · nur Anzeige, keine Itemänderung";
            detailEnchantments.Controls.Clear();List<Dictionary<string,object>> enchants=Rows(Value(item,"enchantments"));
            if(enchants.Count==0) {
                string note=Get(item,"enchantmentError").Length>0?"Verzauberungen konnten nicht bestätigt werden.":"Keine Verzauberungen vorhanden.";
                Label empty=L(note,9,Muted);empty.AutoSize=true;empty.MaximumSize=new Size(300,0);detailEnchantments.Controls.Add(empty);
            }
            foreach(Dictionary<string,object> enchant in enchants.OrderByDescending(enchant=>Bool(enchant,"active",true)).ThenBy(enchant=>Int(enchant,"group",0))) {
                bool active=Bool(enchant,"active",true);
                string level=active?" · Stufe "+Get(enchant,"level"):" · wählbare Option";
                if(Bool(enchant,"gilded",false))level+=" · vergoldet";
                else level+=" · Platz "+Get(enchant,"group");
                Label title=L((active?"◆  ":"◇  ")+EnchantmentName(enchant)+level,10,active?Green:Muted,FontStyle.Bold);
                title.AutoSize=true;title.MaximumSize=new Size(300,0);title.Margin=new Padding(0,6,0,4);detailEnchantments.Controls.Add(title);
                string description=Description(enchant);
                if(description.Length>0){Label text=L(description,9,Muted);text.AutoSize=true;text.MaximumSize=new Size(300,0);text.Margin=new Padding(0,0,0,10);detailEnchantments.Controls.Add(text);}
            }
        }
        private void PopulateActions() {
            string previousToken="";ItemChoice old=actionItem.SelectedItem as ItemChoice;if(old!=null)previousToken=old.ItemToken;
            actionItem.Items.Clear();
            foreach(Dictionary<string,object> item in items)actionItem.Items.Add(new ItemChoice {Slot=Int(item,"slot",-1),ItemToken=Get(item,"itemToken"),CanEdit=Bool(item,"canEditEnchantments",false),Label=ItemName(item)+" · "+T(Get(item,"slotLabel","Slot "+Get(item,"slot")))});
            if(actionItem.Items.Count>0) {
                int selectedIndex=-1;
                for(int index=0;index<actionItem.Items.Count;index++)if(previousToken.Length>0 && ((ItemChoice)actionItem.Items[index]).ItemToken==previousToken){selectedIndex=index;break;}
                if(selectedIndex<0)for(int index=0;index<actionItem.Items.Count;index++)if(((ItemChoice)actionItem.Items[index]).CanEdit){selectedIndex=index;break;}
                actionItem.SelectedIndex=selectedIndex<0?0:selectedIndex;
            }
            PopulateEnchantChoices();UpdateApplyState();
        }
        private void PopulateEnchantChoices() {
            if(actionEnchant==null)return;
            ItemChoice choice=actionItem.SelectedItem as ItemChoice;
            Dictionary<string,object> selected=choice==null?null:items.FirstOrDefault(item=>Get(item,"itemToken")==choice.ItemToken);
            string kind=Get(selected,"category");int bits=kind=="Nahkampf"?1:kind=="Fernkampf"?2:kind=="Rüstung"?8:0;
            EnchantmentChoice old=actionEnchant.SelectedItem as EnchantmentChoice;int oldId=old==null?-1:old.TypeId;
            List<EnchantmentChoice> choices=new List<EnchantmentChoice>();
            if(latest!=null && bits!=0)foreach(Dictionary<string,object> enchant in Rows(Value(latest,"enchantmentCatalog"))) {
                int typeId=Int(enchant,"typeId",Int(enchant,"id",-1));
                if(typeId>=0 && (Int(enchant,"categoryBits",0)&bits)!=0)choices.Add(new EnchantmentChoice {TypeId=typeId,Label=EnchantmentName(enchant)});
            }
            actionEnchant.Items.Clear();foreach(EnchantmentChoice enchant in choices.Where(entry=>entry.Label.Length>0).OrderBy(entry=>entry.Label,StringComparer.CurrentCultureIgnoreCase))actionEnchant.Items.Add(enchant);
            if(actionEnchant.Items.Count>0){int index=0;for(int i=0;i<actionEnchant.Items.Count;i++)if(((EnchantmentChoice)actionEnchant.Items[i]).TypeId==oldId){index=i;break;}actionEnchant.SelectedIndex=index;}
            bool editable=choice!=null && choice.CanEdit && choice.ItemToken.Length>0;
            actionEnchant.Enabled=editable && actionEnchant.Items.Count>0;actionGroup.Enabled=editable;enchantLevel.Enabled=editable;
            if(actionNote!=null)actionNote.Text=bits==0?"Artefakte haben keine regulären Verzauberungsplätze.":!editable?"Verzauberungsdaten dieses Items sind nicht sicher bearbeitbar.":"Regulären Platz wählen. Bestehende Kandidaten werden ersetzt.";
            UpdateApplyState();
        }        private void SelectActionItem(int slot) {for(int i=0;i<actionItem.Items.Count;i++)if(((ItemChoice)actionItem.Items[i]).Slot==slot){actionItem.SelectedIndex=i;break;}}
        private Image ItemImage(Dictionary<string,object> item) {
            string name=Get(item,"iconPath");if(name.Length==0)return missingIcon;
            if(name.StartsWith("resource:",StringComparison.Ordinal)) {
                Image cached;if(imageCache.TryGetValue(name,out cached))return cached;
                try {using(Stream stream=Assembly.GetExecutingAssembly().GetManifestResourceStream(name.Substring(9))) {
                    if(stream==null)return missingIcon;
                    using(Image original=Image.FromStream(stream)){cached=new Bitmap(original);}
                }imageCache[name]=cached;return cached;}catch{return missingIcon;}
            }
            string path=Path.IsPathRooted(name)?name:Path.Combine(AppDomain.CurrentDomain.BaseDirectory,name.TrimStart('/','\\').Replace('/',Path.DirectorySeparatorChar));
            Image image;if(imageCache.TryGetValue(path,out image))return image;
            try {using(Image original=Image.FromFile(path)){image=new Bitmap(original);}imageCache[path]=image;return image;} catch {return missingIcon;}
        }
        private static Image MakeMissingIcon() {
            Bitmap bitmap=new Bitmap(110,110);
            using(Graphics g=Graphics.FromImage(bitmap)) {g.Clear(Color.FromArgb(15,25,18));using(Pen p=new Pen(Border,2))g.DrawRectangle(p,7,7,95,95);using(Font font=new Font("Segoe UI",22))using(Brush brush=new SolidBrush(Muted)) {StringFormat format=new StringFormat {Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center};g.DrawString("?",font,brush,new RectangleF(8,8,94,94),format);}}
            return bitmap;
        }

        private void SaveSmokeResult() {
            string folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-results");Directory.CreateDirectory(folder);
            var result=new Dictionary<string,object>{{"ready",latest!=null},{"error",lastError},{"items",items.Count},{"renderedRows",displayedItems},
                {"emeralds",latest==null?null:Value(latest,"emeralds")},{"gold",latest==null?null:Value(latest,"gold")},
                {"mode","read-only-smoke-test"},{"writeActionsAvailable",false},{"applyEnabled",false},{"browserRequired",false}};
            result["warnings"]=latest==null?null:Value(latest,"warnings");
            result["language"]=ForgeLanguage.English?"en":"de";
            result["itemCatalogCount"]=creationCatalog.Count;
            result["missingGermanNames"]=items.Count(item=>!Bool(item,"nameResolved",false));
            result["missingOriginalImages"]=items.Count(item=>ItemImage(item)==missingIcon);
            result["unknownItemsExplicitlyLabelled"]=items.Where(item=>!Bool(item,"nameResolved",false)).All(item=>ItemName(item).StartsWith(ForgeLanguage.English?"Unverified name · ":"Name nicht zugeordnet · ",StringComparison.Ordinal));
            result["equippedItems"]=items.Count(item=>Get(item,"location")=="equipped");
            result["recognizedBroadswords"]=items.Count(item=>Int(item,"typeId",0)==3201 && ItemName(item)=="Breitschwert");
            result["activeEnchantments"]=items.Sum(item=>Rows(Value(item,"enchantments")).Count(enchant=>Bool(enchant,"active",false)));
            if(items.Count>0) {
                search.Text=ItemName(items[0]);result["searchResultCount"]=inventory.Rows.Count;search.Text="";
                category.SelectedIndex=1;result["meleeFilterRows"]=inventory.Rows.Count;category.SelectedIndex=0;
                if(inventory.Rows.Count>0){inventory.Rows[0].Selected=true;RenderSelection();result["firstDetailName"]=detailName.Text;result["firstDetailPower"]=detailPower.Text;}
                Navigate("actions");
                Button emeraldButton=addEmeraldButton;
                Button goldButton=addGoldButton;
                emeraldButton.PerformClick();goldButton.PerformClick();
                result["localPlanCount"]=plans.Count;result["applyEnabled"]=applyButton.Enabled;
                Dictionary<string,object> preview=json.DeserializeObject(ForgeActions.PreviewJson(queueSessionToken,plans.Select(ClonePlan).ToArray())) as Dictionary<string,object>;
                result["previewSuccess"]=preview!=null && Bool(preview,"success",false);
                result["sessionBindingMatches"]=queueSessionToken==Get(latest,"sessionToken");
                result["manualApplyInvoked"]=false;
                using(Bitmap planner=new Bitmap(ClientSize.Width,ClientSize.Height)){DrawToBitmap(planner,new Rectangle(0,0,ClientSize.Width,ClientSize.Height));planner.Save(Path.Combine(folder,"desktop-planner.png"),System.Drawing.Imaging.ImageFormat.Png);}
                string realSession=Get(latest,"sessionToken");latest["sessionToken"]="self-test-session-change";ValidateQueuedTargets();
                result["sessionChangeClearsQueue"]=plans.Count==0;latest["sessionToken"]=realSession;
                plans.Clear();queueSessionToken=null;RenderPlans();Navigate("live");
            }
            File.WriteAllText(Path.Combine(folder,"desktop-smoke.json"),json.Serialize(result));
            using(Bitmap bitmap=new Bitmap(ClientSize.Width,ClientSize.Height)) {DrawToBitmap(bitmap,new Rectangle(0,0,ClientSize.Width,ClientSize.Height));bitmap.Save(Path.Combine(folder,"desktop-overview.png"),System.Drawing.Imaging.ImageFormat.Png);}
            Environment.ExitCode=latest!=null && Convert.ToBoolean(result["unknownItemsExplicitlyLabelled"]) &&
                !Convert.ToBoolean(result["applyEnabled"]) && result.ContainsKey("previewSuccess") && Convert.ToBoolean(result["previewSuccess"]) &&
                Convert.ToBoolean(result["sessionChangeClearsQueue"]) && Convert.ToInt32(result["localPlanCount"])==2?0:1;
        }

        private static IEnumerable<Control> AllControls(Control parent) {
            foreach(Control child in parent.Controls) {yield return child;foreach(Control nested in AllControls(child))yield return nested;}
        }

        private static object Value(Dictionary<string,object> data,string key) {object value;return data!=null && data.TryGetValue(key,out value)?value:null;}
        private static string Get(Dictionary<string,object> data,string key,string fallback) {object value=Value(data,key);return value==null?fallback:Convert.ToString(value,CultureInfo.InvariantCulture);}
        private static string Get(Dictionary<string,object> data,string key) {return Get(data,key,"");}
        private static int Int(Dictionary<string,object> data,string key,int fallback) {int value;return int.TryParse(Get(data,key),NumberStyles.Integer,CultureInfo.InvariantCulture,out value)?value:fallback;}
        private static bool Bool(Dictionary<string,object> data,string key,bool fallback) {object value=Value(data,key);return value is bool?(bool)value:fallback;}
        private static string Money(object value) {if(value==null)return "—";long number;return long.TryParse(Convert.ToString(value,CultureInfo.InvariantCulture),out number)?number.ToString("N0",ForgeLanguage.Culture):"—";}
        private static string ItemName(Dictionary<string,object> item) {if(ForgeLanguage.English){string english=Get(item,"nameEn");if(english.Length==0)english=Get(item,"internalName","Unknown item");return (Bool(item,"nameResolved",false)?"":"Unverified name · ")+english;}string name=Get(item,"nameDe");return name.Length>0?name:Get(item,"name",T("Unbekanntes Item"));}
        private static string Power(Dictionary<string,object> item) {object value=Value(item,"power");return value==null?"—":Convert.ToString(value,ForgeLanguage.Culture);}
        private static List<Dictionary<string,object>> Rows(object value) {List<Dictionary<string,object>> rows=new List<Dictionary<string,object>>();IEnumerable list=value as IEnumerable;if(list==null || value is string || value is IDictionary)return rows;foreach(object row in list){Dictionary<string,object> data=row as Dictionary<string,object>;if(data!=null)rows.Add(data);}return rows;}
        private static string JoinWarnings(object value) {IEnumerable list=value as IEnumerable;if(list==null || value is string)return value==null?"":value.ToString();List<string> texts=new List<string>();foreach(object row in list)if(row!=null)texts.Add(row.ToString());return string.Join(" · ",texts);}
        private sealed class ItemChoice {public int Slot {get;set;}public string Label {get;set;}public string ItemToken {get;set;}public bool CanEdit {get;set;}}
        private sealed class EnchantmentChoice {public int TypeId {get;set;}public string Label {get;set;}}
        private sealed class BorderedPanel : Panel {
            public BorderedPanel(){DoubleBuffered=true;}
            protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);using(Pen pen=new Pen(Border))e.Graphics.DrawRectangle(pen,0,0,Math.Max(0,ClientSize.Width-1),Math.Max(0,ClientSize.Height-1));}
        }
    }
}
