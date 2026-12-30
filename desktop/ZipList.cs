using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
namespace NillyZipPro {
    internal sealed partial class MainForm {
        private void DrawEntry(object sender,DrawListViewSubItemEventArgs e) {
            var g=e.Graphics;var bounds=e.Bounds;
            bool folder=e.Item.Tag is string;
            bool chosen=e.Item.Selected;
            Color bg=chosen?(_dark?Color.FromArgb(60,46,32):Color.FromArgb(255,235,201)):
                ((e.ItemIndex%2==0)?_list.BackColor:(_dark?Color.FromArgb(26,27,33):Color.FromArgb(247,248,251)));
            using(var br=new SolidBrush(bg))g.FillRectangle(br,bounds);
            var flags=TextFormatFlags.NoPrefix|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis;
            Color text=e.ColumnIndex==0?Ink:Muted;
            bounds.Inflate(-7,0);
            if(e.ColumnIndex==0){
                int x=bounds.X+14,y=bounds.Y+bounds.Height/2;
                if(chosen)using(var brush=new SolidBrush(Orange))g.FillRectangle(brush,e.Bounds.X,y-14,3,28);
                g.SmoothingMode=SmoothingMode.AntiAlias;
                if(folder){
                    AkDraw.DrawIcon(g,(string)e.Item.Tag=="UP"?AkIcon.Up:AkIcon.Folder,x,y,16,Orange);
                }else{
                    Color doc=_dark?Color.FromArgb(112,196,230):Color.FromArgb(22,102,137);
                    using(var pen=new Pen(doc,1.35f)){
                        g.DrawPolygon(pen,new[]{new Point(x-6,y-8),new Point(x+1,y-8),new Point(x+6,y-3),new Point(x+6,y+8),new Point(x-6,y+8)});
                        g.DrawLines(pen,new[]{new Point(x+1,y-8),new Point(x+1,y-3),new Point(x+6,y-3)});
                        g.DrawLine(pen,x-3,y+1,x+3,y+1);g.DrawLine(pen,x-3,y+4,x+2,y+4);
                    }
                }
                bounds.X+=31;bounds.Width-=31;
            }else{
                flags|=TextFormatFlags.Right;
                if(e.ColumnIndex==3 && !folder)text=_dark?Color.FromArgb(122,215,165):Color.FromArgb(27,121,78);
            }
            if(bounds.Width>1)TextRenderer.DrawText(g,e.SubItem.Text,FontUi,bounds,text,flags);
        }
    }
}
