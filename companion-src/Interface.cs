using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace CheckpointDesktop {
    internal static class Palette {
        public static readonly Color Background=Color.FromArgb(16,17,19), Rail=Color.FromArgb(20,21,23),
             Card=Color.FromArgb(25,26,29), Field=Color.FromArgb(33,34,38), Line=Color.FromArgb(48,49,54),
             Text=Color.FromArgb(244,243,241), Muted=Color.FromArgb(173,174,182), Accent=Color.FromArgb(255,101,77);
        [DllImport("gdi32.dll",CharSet=CharSet.Unicode)] static extern int AddFontResourceEx(string path,uint flags,IntPtr reserved);
        [DllImport("libfontconfig.so.1")] static extern IntPtr FcConfigGetCurrent();
        [DllImport("libfontconfig.so.1")] static extern bool FcConfigAppFontAddFile(IntPtr config,string path);
        static readonly PrivateFontCollection winFonts=new PrivateFontCollection();
        static FontFamily bodyFamily,headerFamily;
        public static void RegisterFonts() {
            foreach(string name in new[]{"barlow-400.ttf","barlow-700.ttf","barlow-condensed-700.ttf"}){
                string path=Asset(name);if(!File.Exists(path))continue;
                if(Environment.OSVersion.Platform==PlatformID.Win32NT){
                    AddFontResourceEx(path,0x10,IntPtr.Zero); // WinForms native controls use GDI.
                    try{winFonts.AddFontFile(path);}catch(ArgumentException){} // Graphics and Font also consult GDI+.
                }
                else try{FcConfigAppFontAddFile(FcConfigGetCurrent(),path);}catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
            }
            if(Environment.OSVersion.Platform==PlatformID.Win32NT)foreach(var family in winFonts.Families){
                if(family.Name=="Barlow")bodyFamily=family;
                else if(family.Name=="Barlow Condensed")headerFamily=family;
            }
        }
        public static string Asset(string name){return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"assets","tracker","assets",name);}
        public static Font Header(float n){return headerFamily==null?new Font("Barlow Condensed",n,FontStyle.Bold):new Font(headerFamily,n,FontStyle.Bold);}
        public static Font Body(float n,FontStyle style=FontStyle.Regular){return bodyFamily==null?new Font("Barlow",n,style):new Font(bodyFamily,n,style);}
        public static void Glyph(Graphics g,string key,Color color,Rectangle box){
            var saved=g.Save();g.SmoothingMode=SmoothingMode.AntiAlias;g.TranslateTransform(box.X,box.Y);g.ScaleTransform(box.Width/24f,box.Height/24f);
            using(var p=new Pen(color,1.65f)){p.LineJoin=LineJoin.Round;p.StartCap=LineCap.Round;p.EndCap=LineCap.Round;
                switch(key){
                    case "brand":using(var b=new SolidBrush(color)){g.FillPolygon(b,new[]{new Point(1,14),new Point(10,2),new Point(19,2),new Point(10,14)});g.FillPolygon(b,new[]{new Point(4,22),new Point(9,16),new Point(13,16),new Point(23,3),new Point(23,13),new Point(16,22)});}break;
                    case "run":g.DrawRectangle(p,3,3,7,7);g.DrawRectangle(p,14,3,7,7);g.DrawRectangle(p,3,14,7,7);g.DrawRectangle(p,14,14,7,7);break;
                    case "flag":g.DrawLine(p,5,3,5,21);g.DrawPolygon(p,new[]{new Point(5,4),new Point(12,4),new Point(14,6),new Point(21,6),new Point(20,14),new Point(13,14),new Point(11,12),new Point(5,12)});break;
                    case "trophy":g.DrawLines(p,new[]{new Point(7,4),new Point(17,4),new Point(17,10)});g.DrawLine(p,7,4,7,10);g.DrawArc(p,7,5,10,11,0,180);g.DrawLine(p,12,16,12,20);g.DrawLine(p,8,21,16,21);g.DrawArc(p,3,6,5,6,75,210);g.DrawArc(p,16,6,5,6,255,210);break;
                    case "settings":for(int i=0;i<3;i++){int y=5+7*i,x=i==1?15:8;g.DrawLine(p,3,y,x-3,y);g.DrawLine(p,x+3,y,21,y);g.DrawEllipse(p,x-2.5f,y-2.5f,5,5);}break;
                    case "display":g.DrawRectangle(p,2,4,20,13);g.DrawLine(p,12,17,12,21);g.DrawLine(p,8,21,16,21);break;
                    case "report":g.DrawRectangle(p,5,3,14,18);g.DrawLine(p,8,8,16,8);g.DrawLine(p,8,12,16,12);g.DrawLine(p,8,16,13,16);break;
                    case "web":g.DrawEllipse(p,2,2,20,20);g.DrawEllipse(p,8,2,8,20);g.DrawLine(p,3,12,21,12);break;
                    case "clock":g.DrawEllipse(p,3,5,18,17);g.DrawLine(p,12,8,12,14);g.DrawLine(p,12,14,16,16);g.DrawLine(p,9,2,15,2);break;
                    case "check":g.DrawLines(p,new[]{new Point(3,13),new Point(9,18),new Point(21,6)});break;
                    default:g.DrawRectangle(p,3,3,18,18);break;
                }
            }g.Restore(saved);
        }
        public static void Border(Graphics g,Color color,Rectangle bounds) {using(var pen=new Pen(color))g.DrawRectangle(pen,bounds.X,bounds.Y,Math.Max(0,bounds.Width-1),Math.Max(0,bounds.Height-1));}
    }
    internal sealed class ActionButton:Button {
        protected override void OnPaint(PaintEventArgs e){
            Color background=BackColor;
            if(Enabled&&ClientRectangle.Contains(PointToClient(Cursor.Position)))background=FlatAppearance.MouseOverBackColor;
            e.Graphics.Clear(background);
            Palette.Border(e.Graphics,FlatAppearance.BorderColor,ClientRectangle);
            TextRenderer.DrawText(e.Graphics,Text,Font,ClientRectangle,Enabled?ForeColor:Color.FromArgb(148,148,155),TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine);
            if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(e.Graphics,Rectangle.Inflate(ClientRectangle,-3,-3),ForeColor,background);
        }
    }
    internal sealed class BrandPanel:Control {
        readonly Font title=Palette.Header(19);
        public BrandPanel(){AccessibleName="Checkpoint";DoubleBuffered=true;Height=68;Dock=DockStyle.Top;}
        protected override void OnPaint(PaintEventArgs e){
            int y=(Height-25)/2;Palette.Glyph(e.Graphics,"brand",Palette.Accent,new Rectangle(15,y,26,26));
            TextRenderer.DrawText(e.Graphics,"CHECKPOINT",title,new Rectangle(47,0,Width-49,Height),Palette.Text,TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix|TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);
            using(var p=new Pen(Palette.Line))e.Graphics.DrawLine(p,0,Height-1,Width,Height-1);
        }
        protected override void Dispose(bool d){if(d)title.Dispose();base.Dispose(d);}
    }
    internal sealed class RailButton:Button {
        readonly string key;public bool Current;
        public RailButton(string label,string icon){key=icon;Text=label;AccessibleName=label;Font=Palette.Body(11,FontStyle.Bold);Height=43;FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;BackColor=Palette.Rail;Cursor=Cursors.Hand;SetStyle(ControlStyles.OptimizedDoubleBuffer,true);}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;bool hover=ClientRectangle.Contains(PointToClient(Cursor.Position));g.Clear(Current?Color.FromArgb(51,32,30):hover?Palette.Field:Palette.Rail);
            Color ink=Current?Color.FromArgb(255,139,115):Palette.Muted;
            if(Current)using(var b=new SolidBrush(Palette.Accent))g.FillRectangle(b,0,10,3,Math.Max(4,Height-20));
            Palette.Glyph(g,key,ink,new Rectangle(13,(Height-17)/2,17,17));
            TextRenderer.DrawText(g,Text,Font,new Rectangle(39,0,Width-42,Height),ink,TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix|TextFormatFlags.VerticalCenter|TextFormatFlags.Left|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPadding);
            if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(ClientRectangle,-3,-3),ink,BackColor);
        }
    }
    internal sealed class GameHero:Control {
        readonly Font title=Palette.Header(39),small=Palette.Body(9,FontStyle.Bold),meta=Palette.Body(10);
        string id="",name="Select a game";Bitmap artwork;
        public GameHero(){Height=154;DoubleBuffered=true;AccessibleRole=AccessibleRole.Graphic;}
        public void ShowGame(string gameId,string gameName){
            if(id==gameId&&name==gameName)return;id=gameId;name=gameName;
            if(artwork!=null){artwork.Dispose();artwork=null;}
            string file=id=="412020"||id=="1449560"?"metro-hero.jpg":id=="504230"?"celeste-hero.jpg":id=="367520"?"hollow-hero.jpg":null;
            try{if(file!=null&&File.Exists(Palette.Asset(file))){using(var image=Image.FromFile(Palette.Asset(file)))artwork=new Bitmap(image);}}catch(IOException){}
            AccessibleName="Game spotlight: "+name;Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;int w=Width,h=Height;if(w<2||h<2)return;
            g.Clear(Color.FromArgb(38,39,43));
            if(artwork!=null){float scale=Math.Max((float)w/artwork.Width,(float)h/artwork.Height);
                float dw=artwork.Width*scale,dh=artwork.Height*scale;g.InterpolationMode=InterpolationMode.HighQualityBilinear;
                g.DrawImage(artwork,(w-dw)/2,(h-dh)/2,dw,dh);}
            using(var shade=new LinearGradientBrush(ClientRectangle,Color.FromArgb(245,12,13,15),Color.FromArgb(32,12,13,15),0f))g.FillRectangle(shade,ClientRectangle);
            using(var pen=new Pen(Palette.Accent,2))g.DrawLine(pen,23,29,44,29);
            TextRenderer.DrawText(g,"GAME SPOTLIGHT",small,new Rectangle(53,17,w-65,24),Color.FromArgb(255,149,127),TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g,name.ToUpperInvariant(),title,new Rectangle(22,39,w-45,h-74),Palette.Text,TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPadding);
            string genre=id=="412020"||id=="1449560"?"Survival FPS":id=="504230"?"Precision platformer":id=="367520"?"Metroidvania":"App "+id;
            TextRenderer.DrawText(g,"Steam  ·  "+genre,meta,new Rectangle(24,h-38,w-42,25),Color.FromArgb(223,223,227),TextFormatFlags.NoPadding|TextFormatFlags.VerticalCenter);
            Palette.Border(g,Color.FromArgb(61,59,60),ClientRectangle);
        }
        protected override void Dispose(bool d){if(d){if(artwork!=null)artwork.Dispose();title.Dispose();small.Dispose();meta.Dispose();}base.Dispose(d);}
    }
    // Width-sensitive vertical sections allow the same content to fit a compact laptop or a wide display.
    internal sealed class Stack:Panel {
        readonly Dictionary<Control,int> heights=new Dictionary<Control,int>();
        readonly bool surface;
        readonly int gap;
        bool arranging;
        public Stack(bool card=false,int spacing=9){surface=card;gap=spacing;BackColor=card?Palette.Card:Palette.Background;Padding=card?new Padding(16):new Padding(0);DoubleBuffered=true;}
        public void Place(Control c,int height=0){heights.Add(c,height);Controls.Add(c);if(height==0 && c is Label)c.TextChanged+=(s,e)=>{if(!IsDisposed)PerformLayout();};}
        public int ContentHeight(int w,bool layout){
            int inner=Math.Max(20,w-Padding.Horizontal),y=Padding.Top;
            foreach(Control c in Controls){
                int size;heights.TryGetValue(c,out size);
                if(size==0){
                    if(c is Stack)size=((Stack)c).ContentHeight(inner,false);
                    else if(c is Pair)size=((Pair)c).ContentHeight(inner);
                    else if(c is FlowLayoutPanel)size=Math.Max(32,((FlowLayoutPanel)c).GetPreferredSize(new Size(inner,0)).Height);
                    else if(c is Label)size=Math.Max(c.Font.Height+2,TextRenderer.MeasureText(c.Text==" "?" ":c.Text,c.Font,new Size(inner,9000),TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix).Height+3);
                    else size=c.PreferredSize.Height;
                }
                if(layout){Rectangle b=new Rectangle(Padding.Left,y,inner,Math.Max(1,size));if(c.Bounds!=b)c.Bounds=b;}
                y+=size+gap;
            }
            return y-(Controls.Count>0?gap:0)+Padding.Bottom;
        }
        protected override void OnLayout(LayoutEventArgs e){base.OnLayout(e);if(arranging||heights==null||Width<20)return;arranging=true;try{ContentHeight(Width,true);}finally{arranging=false;}}
        protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);if(surface)Palette.Border(e.Graphics,Palette.Line,ClientRectangle);}
    }
    internal sealed class Pair:Panel {
        readonly Stack left,right;
        public Pair(Stack a,Stack b){left=a;right=b;Controls.Add(a);Controls.Add(b);BackColor=Palette.Background;}
        public int ContentHeight(int w){if(w<610)return left.ContentHeight(w,false)+12+right.ContentHeight(w,false);int a=(w-12)/2;return Math.Max(left.ContentHeight(a,false),right.ContentHeight(w-12-a,false));}
        protected override void OnLayout(LayoutEventArgs e){base.OnLayout(e);if(left==null||right==null)return;int w=Math.Max(20,Width);
            if(w<610){int h=left.ContentHeight(w,false);left.SetBounds(0,0,w,h);right.SetBounds(0,h+12,w,right.ContentHeight(w,false));}
            else{int a=(w-12)/2;int h=ContentHeight(w);left.SetBounds(0,0,a,h);right.SetBounds(a+12,0,w-12-a,h);}}
    }
    internal sealed class SectionTitle:Control {
        readonly string key;public SectionTitle(string text,string icon){Text=text;key=icon;AccessibleName=text;Font=Palette.Header(16);}
        protected override void OnPaint(PaintEventArgs e){Palette.Glyph(e.Graphics,key,Palette.Accent,new Rectangle(0,(Height-18)/2,18,18));TextRenderer.DrawText(e.Graphics,Text,Font,new Rectangle(28,0,Width-28,Height),Palette.Text,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPadding);}
    }
    public sealed class AchievementDisplay {
        public readonly string Title,Description,Status,ImagePath;
        public AchievementDisplay(string title,string description,string status,string imagePath=null){Title=title??"";Description=description??"";Status=status??"Unknown";ImagePath=imagePath;}
        public override string ToString(){return Title+" · "+Status;}
    }
    internal sealed class AchievementList:ListBox {
        readonly Dictionary<string,Image> icons=new Dictionary<string,Image>(StringComparer.OrdinalIgnoreCase);
        readonly Font title=Palette.Body(10,FontStyle.Bold),detail=Palette.Body(9),badge=Palette.Body(8,FontStyle.Bold);
        public AchievementList(){DrawMode=DrawMode.OwnerDrawFixed;ItemHeight=53;IntegralHeight=false;BorderStyle=BorderStyle.None;BackColor=Palette.Card;ForeColor=Palette.Text;}
        Image Lookup(string path){
            if(String.IsNullOrEmpty(path))return null;
            Image image;if(icons.TryGetValue(path,out image))return image;
            // Decode only local assets supplied by or downloaded into the desktop app.
            if(!File.Exists(path))return null;
            try{using(var original=Image.FromFile(path))image=new Bitmap(original,32,32);}catch(Exception ex)when(ex is IOException||ex is ArgumentException||ex is OutOfMemoryException){image=null;}
            if(icons.Count>=150){foreach(var item in icons.Values)if(item!=null)item.Dispose();icons.Clear();}
            icons[path]=image;return image;
        }
        protected override void OnDrawItem(DrawItemEventArgs e){
            if(e.Index<0||e.Index>=Items.Count)return;var data=Items[e.Index] as AchievementDisplay;
            if(data==null)data=new AchievementDisplay(Convert.ToString(Items[e.Index]),"","Unknown");
            var rect=e.Bounds;Graphics g=e.Graphics;bool selected=(e.State&DrawItemState.Selected)!=0;
            using(var b=new SolidBrush(selected?Color.FromArgb(42,34,35):Palette.Card))g.FillRectangle(b,rect);
            var pos=new Rectangle(rect.X+3,rect.Y+(rect.Height-32)/2,32,32);var img=Lookup(data.ImagePath);
            if(img!=null)g.DrawImage(img,pos);else{using(var b=new SolidBrush(Palette.Field))g.FillRectangle(b,pos);Palette.Glyph(g,data.Status=="Unlocked"?"check":"trophy",data.Status=="Unlocked"?Palette.Accent:Palette.Muted,Rectangle.Inflate(pos,-8,-8));}
            var stateRect=new Rectangle(rect.Right-78,rect.Y,72,rect.Height);var textRect=new Rectangle(rect.X+46,rect.Y+4,Math.Max(20,rect.Width-132),data.Description.Length==0?rect.Height-8:22);
            TextRenderer.DrawText(g,data.Title,title,textRect,Palette.Text,TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPadding);
            if(data.Description.Length>0){textRect.Y+=24;textRect.Height=20;TextRenderer.DrawText(g,data.Description,detail,textRect,Palette.Muted,TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPadding);}
            TextRenderer.DrawText(g,data.Status,badge,stateRect,data.Status=="Unlocked"?Color.FromArgb(146,213,167):Palette.Muted,TextFormatFlags.Right|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);
            using(var p=new Pen(Palette.Line))g.DrawLine(p,rect.Left,rect.Bottom-1,rect.Right,rect.Bottom-1);
            if(selected&&Focused)e.DrawFocusRectangle();
        }
        protected override void Dispose(bool d){if(d){foreach(var item in icons.Values)if(item!=null)item.Dispose();title.Dispose();detail.Dispose();badge.Dispose();}base.Dispose(d);}
    }
}
