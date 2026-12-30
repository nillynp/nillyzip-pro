using System;
using System.Windows.Forms;
using System.Drawing;
using System.Drawing.Drawing2D;
using Glyph=NillyHub.AkIcon;
using Draw=NillyHub.AkDraw;
namespace NillyZipPro
{
    internal sealed partial class MainForm
    {
        private Button _account;
        private Label _logo;
        private Panel _brand;
        private ZipProfile Profile;
        private bool Dark {get{return _dark;}}
        private Color Ink {get{return (_dark ? Color.FromArgb(242,244,249) : Color.FromArgb(32,34,41));}}
        private Color Orange {get{return (_dark ? Color.FromArgb(252,150,31) : Color.FromArgb(165,76,0));}}
        private Color Surface {get{return (_dark ? Color.FromArgb(36,39,47) : Color.White);}}
        private Color Muted {get{return (_dark ? Color.FromArgb(165,175,195) : Color.FromArgb(83,95,115));}}
        private void ChangeTheme(){Profile.ChangeTheme();_dark=Profile.Options.Dark;ApplyTheme();}
        private void SyncOptions(){
            Profile.Options.Asc=_sortAsc; Profile.Options.Column=_sortCol;
        }
        internal bool ReloadProfile { get{return Profile.ReloadProfile;} }
        private void BuildSuiteBar() {
            _brand=new Panel{Dock=DockStyle.Top,Height=60,Width=ClientSize.Width};
            _logo=new Label {Text="NillyZip Pro",Font=new Font("Segoe UI",11.5f,FontStyle.Bold),Bounds=new Rectangle(50,0,144,58),TextAlign=ContentAlignment.MiddleLeft};
            _brand.Controls.Add(_logo);
            _togglePreview=MkBtn("Προεπισκόπηση",156,AkKind.Secondary,AkIcon.Split,delegate{
                Profile.Options.Preview=!Profile.Options.Preview;ArrangePreview();
            });
            _togglePreview.SetBounds(ClientSize.Width-287,12,156,36);
            _brand.Controls.Add(_togglePreview);_togglePreview.Anchor=AnchorStyles.Top|AnchorStyles.Right;
            _togglePreview.AccessibleName="Εμφάνιση ή απόκρυψη προεπισκόπησης";
            var logo=NillyHub.IconLoader.LoadEmbeddedResourceIcon("NillyZipPro.ico",22);
            if(logo==null && Icon!=null)logo=Icon.ToBitmap();
            _brand.Paint+=delegate(object sender,PaintEventArgs e) {
                if(logo!=null)e.Graphics.DrawImage(logo,20,19,22,22);
                
            };
            _brand.Disposed+=delegate {if(logo!=null)logo.Dispose();};
            _account=new Button {Text="",FlatStyle=FlatStyle.Flat,Width=57,Height=42,Cursor=Cursors.Hand,AccessibleName="Λογαριασμός"};
            _account.FlatAppearance.BorderSize=0;
            _account.Paint+=delegate(object sender,PaintEventArgs e){
                var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
                var c=!_signed?Ink:Orange;
                using(var brush=new SolidBrush(Surface))g.FillEllipse(brush,4,5,32,32);
                using(var p=new Pen(!_signed?Muted:c,1f))g.DrawEllipse(p,4,5,32,32);
                Draw.DrawIcon(g,Glyph.Person,20,21,19,c);
                using(var p=new Pen(c,1.5f))g.DrawLines(p,new Point[]{new Point(43,19),new Point(47,23),new Point(51,19)});
            };
            _account.Click+=delegate{ShowAccountMenu();};
            _brand.Controls.Add(_account);
            _btnTheme.SetBounds(ClientSize.Width-119,12,37,36);
            _brand.Controls.Add(_btnTheme);_btnTheme.Anchor=AnchorStyles.Top|AnchorStyles.Right;
            _brand.Paint+=delegate(object o,PaintEventArgs e){using(var p=new Pen(_split.BackColor))e.Graphics.DrawLine(p,0,59,_brand.Width,59);};
            _account.Location=new Point(ClientSize.Width-72,9);
            _account.Anchor=AnchorStyles.Top|AnchorStyles.Right;
        }
        private ContextMenuStrip AccountMenu() {
            var menu=NillyHub.HubMenuColors.CreateMenu(Dark,new Font("Segoe UI",10f));
            var header=menu.Items.Add(Profile.Member?"Nilly Graphics   ·   Συνδεδεμένος":"Nilly Graphics   ·   Επισκέπτης");
            header.ForeColor=Orange;
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(Profile.Member?"Ο λογαριασμός μου":"Σύνδεση / Εγγραφή",null,delegate {BeginInvoke((Action)ManageAccount);});
            menu.Items.Add(Dark?"Φωτεινό θέμα":"Σκούρο θέμα",null,delegate{ChangeTheme();});
            foreach(ToolStripItem item in menu.Items)if(!(item is ToolStripSeparator))item.Padding=new Padding(10,9,10,9);
            return menu;
        }
        private void ShowAccountMenu(){
            var menu=AccountMenu();
            menu.Closed+=delegate {BeginInvoke((Action)delegate{menu.Dispose();});};
            menu.Show(_account,new Point(_account.Width-menu.PreferredSize.Width,_account.Height+4));
        }

        private bool _signed;
        internal bool Busy;
        private void ManageAccount(){
            if(Busy || IsDisposed)return;
            if(_busy || _internalDrag){
                MessageBox.Show(this,"Περίμενε να ολοκληρωθεί η τρέχουσα εργασία.","NillyZip Pro");return;
            }
            SyncOptions();
            Busy=true;
            try {Profile.ManageAccount(this);}
            finally{Busy=false;}
            if(Profile.ReloadProfile)Close();
        }

        private AkButton _togglePreview;
        private Panel _searchFrame;
        private void CreateSearchBox(){
            _searchFrame=new Panel{Dock=DockStyle.Right,Width=255,Padding=new Padding(32,7,60,3),Cursor=Cursors.IBeam};
            _txtSearch.BorderStyle=BorderStyle.None;
            _txtSearch.Dock=DockStyle.Fill;
            _txtSearch.AccessibleName="Αναζήτηση στο αρχείο";
            _searchFrame.Controls.Add(_txtSearch);
            _searchFrame.Paint+=delegate(object sender,PaintEventArgs e){
                var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
                int w=_searchFrame.Width,h=_searchFrame.Height;
                if(w<70||h<8)return;
                using(var p=AkDraw.RoundRect(.5f,.5f,w-1,h-1,8))
                using(var fill=new SolidBrush(_txtSearch.BackColor))
                using(var outline=new Pen(_txtSearch.Focused?Orange:_split.BackColor)){
                    g.FillPath(fill,p);g.DrawPath(outline,p);
                }
                AkDraw.DrawIcon(g,AkIcon.Search,16,h/2,14,Muted);
                TextRenderer.DrawText(g,"Ctrl+F",FontSub,new Rectangle(w-54,0,47,h),Muted,TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter);
            };
            _searchFrame.Click+=delegate{_txtSearch.Focus();};
            _searchFrame.Resize+=delegate{_searchFrame.Invalidate();};
            _txtSearch.Enter+=delegate{_searchFrame.Invalidate();};
            _txtSearch.Leave+=delegate{_searchFrame.Invalidate();};
            _pathBar.Controls.Add(_searchFrame);
        }
        private void SizePreviewText(){
            if(_txtPreview.Width<60||_txtPreview.Height<30)return;
            int lines=_txtPreview.GetLineFromCharIndex(_txtPreview.TextLength)+1;
            var bars=lines*_txtPreview.Font.Height+10>_txtPreview.Height?ScrollBars.Vertical:ScrollBars.None;
            if(_txtPreview.ScrollBars!=bars)_txtPreview.ScrollBars=bars;
        }
        private void ArrangePreview(){
            if(_split==null || _togglePreview==null)return;
            bool open=!String.IsNullOrEmpty(_currentArchive);
            bool show=open && Profile.Options.Preview && ClientSize.Width>=895;
            _togglePreview.Visible=open && ClientSize.Width>=895;
            _togglePreview.Active=show;
            _togglePreview.Kind=show?AkKind.AccentOutline:AkKind.Secondary;
            _togglePreview.Invalidate();
            _split.Panel2Collapsed=!show;
            if(show && _split.Width>=895 && _split.SplitterDistance<520)
                _split.SplitterDistance=Math.Max(520,_split.Width-320);
            _pathBar.Visible=open;
            _header.Visible=open;
        }
        private void DrawWelcome(object sender,PaintEventArgs e){
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            int x=_emptyCard.Width/2;
            using(var pen=new Pen(Orange,2.4f)){
                pen.LineJoin=LineJoin.Round;
                g.DrawLines(pen,new[]{new Point(x-38,71),new Point(x-38,24),new Point(x-9,24),new Point(x+1,34),new Point(x+38,34),new Point(x+38,80),new Point(x-38,80),new Point(x-38,71)});
                g.DrawLine(pen,x-37,43,x+37,43);
                for(int i=0;i<5;i++)g.DrawLine(pen,x-4+i%2*4,45+4*i,x+i%2*4,45+4*i);
                g.DrawRectangle(pen,x-3,64,7,8);
            }
        }
        private void SetPalette(){
            _brand.BackColor=_header.BackColor;
            _searchFrame.Invalidate();_logo.ForeColor=Ink;_account.ForeColor=Ink;
            _togglePreview.Dark=_dark;
            _account.Invalidate();_brand.Invalidate();_list.Invalidate();_emptyCard.Invalidate();
            _lblCredit.ForeColor=Muted;
            _lblCredit.Text=_signed?"Συνδεδεμένος   ·   Τοπικές ρυθμίσεις":"Επισκέπτης   ·   Προσωρινές ρυθμίσεις";
            _account.AccessibleName=_signed?"Ο λογαριασμός μου":"Σύνδεση ή εγγραφή";
            _btnTheme.AccessibleName=_dark?"Φωτεινό θέμα":"Σκούρο θέμα";
            _btnTheme.Hint=_btnTheme.AccessibleName;
            ArrangePreview();
        }
    }
}
