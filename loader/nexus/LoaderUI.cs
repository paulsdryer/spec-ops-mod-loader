using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace LineLoader {
    internal static class PaintKit {
        internal static readonly Color Back=C(10), Header=C(15), Card=C(20), Hover=C(32),
            Chosen=C(35), Stroke=C(54), Soft=C(175), Faint=C(126), White=C(248), Black=C(9);
        internal static Color C(int shade) { return Color.FromArgb(shade,shade,shade); }
        internal static Font Type(float pixels,bool bold) {
            return new Font(bold ? "Segoe UI Semibold" : "Segoe UI",pixels,FontStyle.Regular,GraphicsUnit.Pixel);
        }
        internal static void Text(Graphics g,string s,Font font,Rectangle r,Color color,TextFormatFlags align=TextFormatFlags.Left) {
            if(r.Width<2 || r.Height<2 || String.IsNullOrEmpty(s))return;
            TextRenderer.DrawText(g,s,font,r,color,TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | align);
        }
        internal static void Fill(Graphics g,Rectangle r,Color color) {
            if(r.Width<=0 || r.Height<=0)return;
            using(var b=new SolidBrush(color))g.FillRectangle(b,r);
        }
        internal static void Outline(Graphics g,Rectangle r,Color color,bool dash=false) {
            using(var p=new Pen(color)) {
                if(dash)p.DashPattern=new float[]{5,4};
                g.DrawRectangle(p,r.X,r.Y,r.Width-1,r.Height-1);
            }
        }
        internal static void Glyph(Graphics g,string key,Rectangle box,Color ink) {
            var state=g.Save();
            g.TranslateTransform(box.X,box.Y);
            g.ScaleTransform(box.Width/24f,box.Height/24f);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var p=new Pen(ink,1.65f)) {
                p.StartCap=LineCap.Round;p.EndCap=LineCap.Round;p.LineJoin=LineJoin.Round;
                switch(key) {
                case "logo":
                    g.DrawPolygon(p,new[]{new Point(2,7),new Point(12,2),new Point(22,7),new Point(12,12)});
                    g.DrawLines(p,new[]{new Point(2,12),new Point(12,17),new Point(22,12)});
                    g.DrawLines(p,new[]{new Point(2,17),new Point(12,22),new Point(22,17)});
                    break;
                case "package":
                    g.DrawPolygon(p,new[]{new Point(3,6),new Point(12,2),new Point(21,6),new Point(21,17),new Point(12,22),new Point(3,17)});
                    g.DrawLines(p,new[]{new Point(3,6),new Point(12,11),new Point(21,6)});
                    g.DrawLine(p,12,11,12,22);g.DrawLine(p,7,4,16,8);break;
                case "files":
                    g.DrawLine(p,12,4,12,20);g.DrawLine(p,4,12,20,12);break;
                case "folder":
                    g.DrawPolygon(p,new[]{new Point(2,4),new Point(9,4),new Point(12,7),new Point(22,7),new Point(22,20),new Point(2,20)});
                    g.DrawLine(p,2,10,22,10);break;
                case "refresh":
                    g.DrawArc(p,3,3,18,18,-29,293);
                    g.DrawLines(p,new[]{new Point(8,2),new Point(12,3),new Point(10,7)});break;
                case "restore":
                    g.DrawArc(p,4,4,17,17,-150,283);
                    g.DrawLines(p,new[]{new Point(5,3),new Point(5,9),new Point(11,9)});break;
                case "drop":
                case "install":
                    g.DrawLine(p,12,3,12,15);g.DrawLines(p,new[]{new Point(7,10),new Point(12,15),new Point(17,10)});
                    g.DrawLines(p,new[]{new Point(3,15),new Point(3,20),new Point(21,20),new Point(21,15)});break;
                case "check":
                    p.Width=2.6f;g.DrawLines(p,new[]{new Point(4,12),new Point(10,18),new Point(20,6)});break;
                case "unselect":
                    g.DrawRectangle(p,3,3,18,18);break;
                case "ok":
                    g.DrawEllipse(p,2,2,20,20);
                    g.DrawLines(p,new[]{new Point(7,12),new Point(11,16),new Point(17,9)});break;
                case "close":g.DrawLine(p,5,5,19,19);g.DrawLine(p,5,19,19,5);break;
                case "min":g.DrawLine(p,4,13,20,13);break;
                case "max":g.DrawRectangle(p,5,5,14,14);break;
                case "normal":g.DrawRectangle(p,4,8,12,12);g.DrawLines(p,new[]{new Point(8,8),new Point(8,4),new Point(20,4),new Point(20,16),new Point(16,16)});break;
                }
            }
            g.Restore(state);
        }
    }

    internal sealed class InkButton : Button {
        internal string Glyph;
        internal bool Primary,Chrome;
        bool inside;
        internal InkButton(string name,string glyph,int tab) {
            Text=name;AccessibleName=name;Glyph=glyph;TabIndex=tab;
            Cursor=Cursors.Hand;FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;
            BackColor=PaintKit.Card;ForeColor=PaintKit.White;UseMnemonic=false;
            SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
        }
        protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);inside=true;Invalidate();}
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);inside=false;Invalidate();}
        protected override void OnPaint(PaintEventArgs e) {
            var g=e.Graphics;
            bool over=inside && Enabled;
            Color bg=Chrome?(over?(Glyph=="close"?Color.FromArgb(173,42,38):PaintKit.Hover):PaintKit.Header):
                (over?(Capture?PaintKit.C(60):PaintKit.C(44)):(Primary&&Enabled?PaintKit.C(33):PaintKit.Card));
            g.Clear(bg);
            if(!Chrome)PaintKit.Outline(g,ClientRectangle,Enabled && (Primary || Focused)?PaintKit.White:over?PaintKit.Soft:PaintKit.Stroke);
            Color color=Enabled?PaintKit.White:PaintKit.Faint;
            int icon=(int)Math.Round(Font.Size*(Chrome?1.12:1.30));
            int gap=Text.Length>0 ? (int)Math.Round(Font.Size*.59):0;
            int width=Text.Length>0?TextRenderer.MeasureText(g,Text,Font,Size.Empty,TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix).Width:0;
            int x=(Width-icon-gap-width)/2;
            PaintKit.Glyph(g,Glyph,new Rectangle(x,(Height-icon)/2,icon,icon),color);
            PaintKit.Text(g,Text,Font,new Rectangle(x+icon+gap,0,Width-x-icon-gap,Height),color);
            if(Focused && ShowFocusCues)ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(ClientRectangle,-4,-4),PaintKit.White,bg);
        }
    }

    // Paint the visible slice only. The selected set is independent of the installed state.
    internal sealed class Library : Control {
        internal List<Item> Rows=new List<Item>();
        internal readonly HashSet<string> Chosen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        internal Action SelectionChanged;
        internal string ChangeNotice="";
        internal static string Choose(List<Item> rows, HashSet<string> chosen, Item item){
            if(item.PreviousInstall)return item.Detail;
            if(item.Unavailable)return "Source unavailable. Reconnect it and click Refresh.";
            if(item.EmptyImport)return item.Detail;
            return ApplyChoice(rows,chosen,item);
        }
        // A retained choice can temporarily be offline. Apply the usual
        // exclusivity rules without admitting new unavailable sources.
        internal static string ApplyChoice(List<Item> rows,HashSet<string> chosen,Item item){
            string notice="";
            if(item.OutfitSlots!=0){
                var replaced=new List<string>();
                foreach(var row in rows)
                    if((row.OutfitSlots&item.OutfitSlots)!=0 && Id(row)!=Id(item) && chosen.Remove(Id(row)))
                        replaced.Add(row.Title);
                if(replaced.Count==1)notice="Changed outfits. Unchecked "+replaced[0]+".";
                if(replaced.Count>1)notice="Changed outfits. Unchecked "+replaced.Count+" overlapping looks.";
            }
            if(item.Variant!=null&&!Intake.CampaignOption(item.Variant)){
                foreach(var other in rows)
                    if(other.Variant!=null&&!Intake.CampaignOption(other.Variant)&&String.Equals(item.Path,other.Path,StringComparison.OrdinalIgnoreCase)
                        &&!Service.SeparateCap(item,other))
                        chosen.Remove(Id(other));
            }
            if(Intake.CampaignOption(item.Variant)){
                foreach(var other in rows)
                    if(String.Equals(item.Path,other.Path,StringComparison.OrdinalIgnoreCase)&&
                       Intake.CampaignOption(other.Variant)&&(other.Variant==Intake.CampaignAll)!=(item.Variant==Intake.CampaignAll))
                        chosen.Remove(Id(other));
            }
            // Overlap is decided by the same planner in either click order.
            // Keep possible layers checked until the user sees the conflict.
            if(!item.Full&&item.WeaponSet&&!item.IncludesSquad){
                foreach(var previous in rows){
                    if(previous.Full||!previous.WeaponSet||previous.IncludesSquad||Id(previous)==Id(item))continue;
                    if(chosen.Remove(Id(previous)))notice="Weapon selection changed. Unchecked "+previous.Title+".";
                }
            }
            chosen.Add(Id(item));
            return notice;
        }
        internal Action<Item> ForgetImport;
        internal Action<string> UserUnchecked;
        internal bool Locked, Loading;
        int first,focus,hot=-1,grip;
        bool sliding;
        float scale=1;
        readonly ToolTip tip=new ToolTip { InitialDelay=525,ReshowDelay=160,AutoPopDelay=12000 };
        Font title,sub,small;
        int S(int n){return (int)Math.Round(n*scale);}
        int ShownRows { get {return Math.Max(1,(Height+S(15))/S(65));} }
        int RowY(int relativeIndex) {return relativeIndex*Height/ShownRows;}
        int MaxFirst { get {return Math.Max(0,Rows.Count-ShownRows);} }
        internal int First {get{return first;}}
        internal int RowPixels {get{return RowY(1);}}
        internal static string Id(Item item){return String.IsNullOrEmpty(item.Key)?item.Path:item.Key;}
        internal Library() {
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|
                     ControlStyles.ResizeRedraw|ControlStyles.Selectable,true);
            TabStop=true;AccessibleRole=AccessibleRole.List;AccessibleName="Mod library";
            BackColor=PaintKit.Card;ForeColor=PaintKit.White;
            ScaleUI(1);
        }
        internal void ScaleUI(float value) {
            if(title!=null){title.Dispose();sub.Dispose();small.Dispose();}
            scale=value;
            title=PaintKit.Type(S(15),true);sub=PaintKit.Type(S(13),false);small=PaintKit.Type(S(12),true);
            Invalidate();
        }
        // A disconnected source only knows its installed keys. Keep pending
        // choices as visible, removable offline rows until the source returns.
        internal HashSet<string> Reconcile(List<Item> rows,HashSet<string> selected) {
            var ci=StringComparer.OrdinalIgnoreCase;
            var revised=new HashSet<string>(ci);
            if(selected.Count==0)return revised;
            var current=rows.Where(x=>!x.PreviousInstall).ToLookup(x=>x.Path,ci);
            var keys=rows.Where(x=>!x.PreviousInstall).ToLookup(Id,ci);
            var previous=new HashSet<string>(rows.Where(x=>x.PreviousInstall).Select(x=>x.Path),ci);
            foreach(var group in Rows.Where(x=>!x.PreviousInstall&&selected.Contains(Id(x))).GroupBy(x=>x.Path,ci)){
                var source=current[group.Key];
                var offline=source.FirstOrDefault(x=>x.Unavailable);
                // Locally discovered files under Mods have no saved placeholder.
                bool missing=!source.Any()&&!previous.Contains(group.Key);
                int position=offline==null ? rows.Count : rows.IndexOf(offline);
                if(offline!=null && !offline.Active && offline.Variant==null && !selected.Contains(Id(offline)))
                    rows.RemoveAt(position);
                foreach(var prior in group){
                    var match=keys[Id(prior)].FirstOrDefault();
                    if(offline!=null || missing){
                        if(match==null){
                            match=new Item{Path=prior.Path,Key=Id(prior),Variant=prior.Variant,Title=prior.Title,
                                Unavailable=true,Detail=missing?"Unavailable. Restore this file and click Refresh.":offline.Detail};
                            rows.Insert(position++,match);
                        }
                        // Keep the last known selection rules while the source is
                        // unavailable. Choosing another pack must still replace it.
                        // A freshly verified offline record can now have rules that
                        // were unavailable while the companion file was locked.
                        if(!match.Active||(!match.WeaponSet&&!match.IncludesSquad&&!match.Full&&match.OutfitSlots==0)){
                            match.OutfitSlots=prior.OutfitSlots;
                            match.WeaponSet=prior.WeaponSet;
                            match.IncludesSquad=prior.IncludesSquad;
                            match.Full=prior.Full;
                        }
                        match.Targets=prior.Targets;
                        match.PreviewHash=prior.PreviewHash;
                        match.PreviewStamp=prior.PreviewStamp;
                        match.InstalledHash=prior.InstalledHash;
                        match.ReviewRequired=prior.ReviewRequired;
                        continue;
                    }
                    // A replacement archive can lose an option, collapse to a
                    // single option, or reuse a label for different game files.
                    // Check the preview digest too when a variant was previewed
                    // by content. The same INI path can carry different settings.
                    if(match==null || match.EmptyImport || (match.ReviewRequired&&!prior.ReviewRequired) ||
                        (prior.PreviewHash!=null && prior.PreviewHash!=match.PreviewHash) ||
                        (prior.PreviewStamp!=null && prior.PreviewStamp!=match.PreviewStamp) ||
                        (prior.Targets!=null && (match.Targets==null ||
                            !new HashSet<string>(prior.Targets,ci).SetEquals(match.Targets)))){
                        selected.Remove(Id(prior));
                        revised.Add(group.Key);
                    }
                }
            }
            return revised;
        }
        internal void Replace(List<Item> rows,HashSet<string> selected,string jump) {
            string previous=focus<Rows.Count?Id(Rows[focus]):null;
            Rows=rows;
            Chosen.Clear();
            foreach(var item in Rows)if(!item.EmptyImport&&!item.PreviousInstall&&selected.Contains(Id(item)))Chosen.Add(Id(item));
            focus=Math.Max(0,rows.FindIndex(delegate(Item item){return String.Equals(Id(item),jump??previous,StringComparison.OrdinalIgnoreCase);}));
            hot=-1;tip.SetToolTip(this,"");ScrollTo(first);
            if(jump!=null || previous!=null)Reveal();
            Notify();
        }
        void Notify() {
            AccessibleDescription=Chosen.Count+" selected. Use arrow keys to browse and Space to select.";
            if(SelectionChanged!=null)SelectionChanged();Invalidate();
        }
        internal void Toggle(int i) {
            if(Locked || i<0 || i>=Rows.Count)return;
            focus=i;Reveal();
            string key=Id(Rows[i]);
            if(Chosen.Remove(key)){
                ChangeNotice="";
                if(UserUnchecked!=null)UserUnchecked(key);
            }else ChangeNotice=Choose(Rows,Chosen,Rows[i]);
            Notify();
            ChangeNotice="";
        }
        internal void UnselectAll() {
            if(Locked || Chosen.Count==0)return;
            Chosen.Clear();
            if(UserUnchecked!=null)UserUnchecked(null);
            ChangeNotice="Selection cleared. Installed mods are unchanged.";
            Notify();
            ChangeNotice="";
        }
        void ScrollTo(int i){ first=Math.Min(MaxFirst,Math.Max(0,i));hot=-1;tip.SetToolTip(this,"");Invalidate(); }
        void Reveal(){if(focus<first)ScrollTo(focus);else if(focus>=first+ShownRows)ScrollTo(focus-ShownRows+1);}
        protected override void OnResize(EventArgs e) {base.OnResize(e);if(Rows!=null)ScrollTo(first);}
        protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
        protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
        protected override bool IsInputKey(Keys keys) {
            switch(keys & Keys.KeyCode) {
                case Keys.Up:case Keys.Down:case Keys.PageUp:case Keys.PageDown:case Keys.Home:case Keys.End:return true;
            }
            return base.IsInputKey(keys);
        }
        protected override void OnKeyDown(KeyEventArgs e) {
            base.OnKeyDown(e);
            if(Locked || Rows.Count==0)return;
            switch(e.KeyCode) {
                case Keys.Up:focus--;break;
                case Keys.Down:focus++;break;
                case Keys.Home:focus=0;break;
                case Keys.End:focus=Rows.Count-1;break;
                case Keys.PageUp:focus-=ShownRows;break;
                case Keys.PageDown:focus+=ShownRows;break;
                case Keys.Space:Toggle(focus);break;
                default:return;
            }
            focus=Math.Max(0,Math.Min(focus,Rows.Count-1));Reveal();Invalidate();
            e.SuppressKeyPress=true;e.Handled=true;
        }
        protected override void OnMouseWheel(MouseEventArgs e) {
            base.OnMouseWheel(e);
            if(e.Delta!=0)ScrollTo(first-Math.Sign(e.Delta)*Math.Max(1,Math.Min(3,ShownRows-1)));
        }
        Rectangle Thumb() {
            int length=Height-S(12);
            int h=Math.Max(S(29),length*ShownRows/Math.Max(1,Rows.Count));
            return new Rectangle(Width-S(9),S(6)+(length-h)*first/Math.Max(1,MaxFirst),S(4),h);
        }
        int Hit(Point where) {
            if(!ClientRectangle.Contains(where) || (MaxFirst>0 && where.X>=Width-S(15)))return -1;
            int i=first+((where.Y+1)*ShownRows-1)/Height;
            return i<Rows.Count?i:-1;
        }
        protected override void OnMouseDown(MouseEventArgs e) {
            if(e.Button==MouseButtons.Right && !Locked && ForgetImport!=null){
                int index=Hit(e.Location);
                if(index>=0 && !Rows[index].Active){
                    var row=Rows[index];
                    var menu=new ContextMenuStrip();
                    menu.BackColor=PaintKit.Card;menu.ForeColor=PaintKit.White;menu.ShowImageMargin=false;
                    menu.Items.Add("Forget imported file",null,delegate{ForgetImport(row);});
                    menu.Closed+=delegate{BeginInvoke((MethodInvoker)delegate{menu.Dispose();});};
                    menu.Show(this,e.Location);
                }
                return;
            }
            base.OnMouseDown(e);if(e.Button!=MouseButtons.Left || Locked)return;
            Focus();
            if(MaxFirst>0 && e.X>=Width-S(15)) {
                Rectangle bar=Thumb();
                if(e.Y>=bar.Y && e.Y<bar.Bottom){sliding=true;grip=e.Y-bar.Y;Capture=true;}
                else ScrollTo(first+(e.Y<bar.Y?-ShownRows:ShownRows));
            } else Toggle(Hit(e.Location));
        }
        protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);sliding=false;Capture=false;}
        protected override void OnMouseMove(MouseEventArgs e) {
            base.OnMouseMove(e);
            if(sliding && Capture) {
                ScrollTo((int)Math.Round((e.Y-grip-S(6))*(double)MaxFirst/Math.Max(1,Height-S(12)-Thumb().Height)));
                return;
            }
            int i=Locked?-1:Hit(e.Location);
            Cursor=i<0?Cursors.Default:Cursors.Hand;
            if(i==hot)return;
            hot=i;
            tip.SetToolTip(this,i<0?"":Rows[i].Title+"\n"+Rows[i].Detail+"\n"+Rows[i].Path);
            Invalidate();
        }
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hot=-1;Invalidate();}
        protected override void OnPaint(PaintEventArgs e) {
            var g=e.Graphics;g.Clear(PaintKit.Card);
            if(Rows.Count==0) {
                int mid=Height/2;
                PaintKit.Glyph(g,"package",new Rectangle((Width-S(32))/2,mid-S(47),S(32),S(32)),PaintKit.Faint);
                PaintKit.Text(g,Loading?"Looking for mods…":"Your library is empty",title,new Rectangle(0,mid-S(7),Width,S(24)),PaintKit.White,TextFormatFlags.HorizontalCenter);
                PaintKit.Text(g,Loading?"Checking the game directory":"Drop a mod above or choose files from your computer.",sub,new Rectangle(0,mid+S(18),Width,S(25)),PaintKit.Soft,TextFormatFlags.HorizontalCenter);
            }
            for(int i=first;i<Rows.Count && i-first<ShownRows;i++) {
                int top=RowY(i-first),bottom=RowY(i-first+1),cy=(top+bottom)/2;
                var item=Rows[i];bool chosen=Chosen.Contains(Id(item));
                var row=new Rectangle(0,top,Width,bottom-top);
                if(chosen || hot==i)PaintKit.Fill(g,row,chosen?(i==hot?PaintKit.C(42):PaintKit.Chosen):PaintKit.Hover);
                if(i>first)PaintKit.Fill(g,new Rectangle(0,top,Width,1),PaintKit.C(45));
                var box=new Rectangle(S(18),cy-S(9),S(18),S(18));
                if(item.PreviousInstall) {
                    PaintKit.Fill(g,new Rectangle(box.Left,cy-S(1),box.Width,S(2)),PaintKit.Faint);
                } else if(chosen) {
                    PaintKit.Fill(g,box,PaintKit.White);
                    PaintKit.Glyph(g,"check",Rectangle.Inflate(box,-S(1),-S(1)),PaintKit.Black);
                } else PaintKit.Outline(g,box,i==hot?PaintKit.White:PaintKit.Faint);
                int edge=Width-S(MaxFirst>0?24:18);
                if(item.Active) {
                    int pill=S(87);
                    var r=new Rectangle(edge-pill,cy-S(12),pill,S(24));
                    PaintKit.Outline(g,r,PaintKit.C(95));
                    PaintKit.Glyph(g,"check",new Rectangle(r.Left+S(7),cy-S(7),S(14),S(14)),PaintKit.White);
                    PaintKit.Text(g,"Installed",small,new Rectangle(r.Left+S(25),r.Top,pill-S(28),r.Height),PaintKit.White);
                    edge=r.Left-S(14);
                }
                int start=S(54);
                PaintKit.Text(g,item.Title,title,new Rectangle(start,cy-S(23),edge-start,S(24)),PaintKit.White);
                PaintKit.Text(g,item.Detail,sub,new Rectangle(start,cy+S(1),edge-start,S(22)),PaintKit.Soft);
                if(Focused && ShowFocusCues && i==focus)PaintKit.Outline(g,Rectangle.Inflate(row,-3,-3),PaintKit.Soft,true);
            }
            if(MaxFirst>0)PaintKit.Fill(g,Thumb(),PaintKit.Faint);
            PaintKit.Outline(g,ClientRectangle,PaintKit.Stroke);
        }
        protected override void Dispose(bool disposing) {
            if(disposing){tip.Dispose();title.Dispose();sub.Dispose();small.Dispose();}base.Dispose(disposing);
        }
    }

    public sealed class LoaderForm : Form {
        [DllImport("user32.dll")]static extern bool SetProcessDpiAwarenessContext(IntPtr value);
        [DllImport("user32.dll")]static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")]static extern uint GetDpiForWindow(IntPtr window);
        [DllImport("user32.dll")]static extern bool ReleaseCapture();
        [DllImport("user32.dll")]static extern IntPtr SendMessage(IntPtr hwnd,int message,IntPtr w,IntPtr l);
        [StructLayout(LayoutKind.Sequential)]struct BoundsPx { internal int L,T,R,B; }
        public static void EnableDpi() {
            try { if(SetProcessDpiAwarenessContext(new IntPtr(-4)))return; } catch(EntryPointNotFoundException) {}
            try {SetProcessDPIAware();}catch(EntryPointNotFoundException){}
        }
        internal readonly InkButton AddFiles,AddFolder,UnselectButton,RefreshList,Install,RestoreButton;
        readonly InkButton mini,maxi,quit;
        internal readonly Library List=new Library();
        readonly ToolTip tips=new ToolTip {AutomaticDelay=430,AutoPopDelay=14000};
        readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer{Interval=55};
        Service.SelectionState displayed;
        bool initialSelection=true;
        readonly HashSet<string> startupExcluded=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        HashSet<string> savedImports=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> remembered=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly List<Font> faces=new List<Font>();
        Font brand,section,body,button,caption;
        Rectangle drop,foot,notice;
        float scale=1;
        bool initialized,drag,loaded,rescaling;
        int pulse,active;
        internal bool Busy;
        internal string Result="";
        string task="",hint="";
        volatile string progress="";
        // These are counters for the current phase or archive. Never infer
        // a completion percentage from elapsed time or the archive name.
        static readonly System.Text.RegularExpressions.Regex Meter=new System.Text.RegularExpressions.Regex(
            @"^(?:(?:Checking archive\s+|Staging .+?\s{3})(\d{1,3})%|(?:Staging|Installing|Restoring|Backing up|Preparing|Combining packages|Merging packages|MP Guns|Squad)\s+(\d{1,10})(?:/| of | )(\d{1,10}))(?=\s|$)",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        internal static int PhasePercent(string status){
            var m=Meter.Match(status??"");
            if(!m.Success)return -1;
            long done=m.Groups[1].Success?long.Parse(m.Groups[1].Value):long.Parse(m.Groups[2].Value);
            long total=m.Groups[1].Success?100:long.Parse(m.Groups[3].Value);
            return total==0||done>total?-1:(int)(100*done/total);
        }
        internal Func<string,string,bool> Confirm;
        internal Action<string,string> Problem;
        internal Func<Item[],string,Item> AskSkip;
        internal Action<string,string[]> ShowSkipped;
        int S(int n){return (int)Math.Round(n*scale);}
        Font Face(int size,bool bold) {var f=PaintKit.Type(S(size),bold);faces.Add(f);return f;}
        InkButton Make(string label,string icon,int tab,string about) {
            var b=new InkButton(label,icon,tab);
            if(label==""){b.AccessibleName=about;b.Chrome=true;b.TabStop=false;}
            tips.SetToolTip(b,about);Controls.Add(b);return b;
        }
        public LoaderForm() {
            AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.None;
            StartPosition=FormStartPosition.CenterScreen;Text="Spec Ops: The Line   /   Mod loader";
            BackColor=PaintKit.Back;ForeColor=PaintKit.White;DoubleBuffered=true;
            SetStyle(ControlStyles.ResizeRedraw,true);
            if(File.Exists(Application.ExecutablePath))Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            Confirm=delegate(string name,string message){return MessageBox.Show(this,message,name,MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes;};
            Problem=delegate(string name,string message){MessageBox.Show(this,message,name,MessageBoxButtons.OK,MessageBoxIcon.Warning);};
            AskSkip=(options,reason)=>Conflict.Choose(this,options,reason);
            ShowSkipped=(text,skipped)=>Conflict.Summary(this,text,skipped);
            SuspendLayout();
            AddFiles=Make("Add files","files",0,"Choose archives, packages, presets or weapon settings");
            AddFolder=Make("Add folder","folder",1,"Choose an extracted mod or a squad build folder");
            UnselectButton=Make("Unselect all","unselect",2,"Clear every checkmark without changing installed mods");
            RefreshList=Make("Refresh","refresh",3,"Scan for new mods and update installed status");
            List.TabIndex=4;Controls.Add(List);
            RestoreButton=Make("Restore","restore",5,"Review a restore of your previous setup");
            Install=Make("Install selected","install",6,"Review selected mods before installing");Install.Primary=true;
            mini=Make("","min",7,"Minimize");maxi=Make("","max",8,"Maximize");quit=Make("","close",9,"Close");
            mini.Click+=delegate {WindowState=FormWindowState.Minimized;};
            maxi.Click+=delegate {ToggleMax();};quit.Click+=delegate {Close();};
            AddFiles.Click+=delegate {PickFiles();};AddFolder.Click+=delegate {PickFolder();};
            List.UserUnchecked=delegate(string key){
                if(!initialSelection)return;
                if(key==null){initialSelection=false;startupExcluded.Clear();}
                else startupExcluded.Add(key);
            };
            UnselectButton.Click+=delegate {List.UnselectAll();};
            RefreshList.Click+=delegate {Scan(new string[0],"",false);};
            Install.Click+=delegate {Review();};RestoreButton.Click+=delegate{ReviewRestore();};
            List.SelectionChanged=delegate {Result=(displayed==null?null:displayed.RetryNotice)??List.ChangeNotice;UpdateActions();};
            List.ForgetImport=delegate(Item row){
                if(Busy)return;
                if(List.Rows.Exists(x=>x.Active && String.Equals(x.Path,row.Path,StringComparison.OrdinalIgnoreCase))){
                    Result="Uninstall this mod before forgetting it.";Invalidate();return;
                }
                try{
                    if(displayed==null||displayed.Uncertain){
                        Result="Cannot confirm installed mods. Check Installed.txt and click Refresh before forgetting imports.";
                        Invalidate();return;
                    }
                    Service.Forget(row.Path,displayed);
                    remembered.Remove(row.Path);
                    foreach(var item in List.Rows.Where(x=>String.Equals(x.Path,row.Path,StringComparison.OrdinalIgnoreCase)))
                        List.Chosen.Remove(Library.Id(item));
                    Scan(new string[0],"Import forgotten. Files in the game folder and Mods folder stay listed.",false);
                }catch(Exception ex){Problem("Could not update library",ex.Message);}
            };
            foreach(Control parent in new Control[]{this,List,AddFiles,AddFolder,UnselectButton,RefreshList,Install,RestoreButton}) {
                parent.AllowDrop=true;
                parent.DragEnter+=OnFilesOver;parent.DragOver+=OnFilesOver;
                parent.DragLeave+=delegate {drag=false;Invalidate(drop);};
                parent.DragDrop+=delegate(object sender,DragEventArgs e) {
                    drag=false;Invalidate(drop);
                    if(Busy || !e.Data.GetDataPresent(DataFormats.FileDrop))return;
                    AddPaths((string[])e.Data.GetData(DataFormats.FileDrop));
                };
            }
            timer.Tick+=delegate{pulse=(pulse+1)%36;Invalidate(foot);};
            float dpi;
            using(var g=CreateGraphics())dpi=g.DpiX;
            try {uint actual=GetDpiForWindow(Handle);if(actual>=72)dpi=actual;}catch(EntryPointNotFoundException){}
            var area=Screen.FromHandle(Handle).WorkingArea;
            initialized=true;SetMetrics(dpi,area);
            ClientSize=new Size(Math.Min(area.Width-S(36),S(884)),Math.Min(area.Height-S(44),S(704)));
            Location=new Point(area.Left+(area.Width-Width)/2,area.Top+(area.Height-Height)/2);
            ResumeLayout(false);Arrange();UpdateActions();
        }
        void SetMetrics(float dpi,Rectangle area) {
            rescaling=true;
            scale=Math.Max(.70f,Math.Min(dpi/96f,Math.Min((area.Width-24)/782f,(area.Height-28)/530f)));
            var previous=faces.ToArray();faces.Clear();
            brand=Face(19,true);section=Face(22,true);button=Face(14,true);
            body=Face(16,true);caption=Face(13,false);
            foreach(Control c in Controls)if(c is InkButton)c.Font=button;
            List.ScaleUI(scale);
            foreach(var f in previous)f.Dispose();
            MinimumSize=new Size(S(756),S(516));
            MaximizedBounds=new Rectangle(0,0,area.Width,area.Height);
            rescaling=false;
        }
        protected override void OnShown(EventArgs e) {
            base.OnShown(e);
            if(!loaded){loaded=true;Scan(Environment.GetCommandLineArgs().Skip(1).Where(x=>File.Exists(x)||Directory.Exists(x)).ToArray(),"",false);}
        }
        protected override void OnResize(EventArgs e) {
            base.OnResize(e);
            if(initialized && !rescaling && WindowState!=FormWindowState.Minimized)Arrange();
        }
        void ToggleMax() {
            if(WindowState==FormWindowState.Maximized)WindowState=FormWindowState.Normal;
            else {
                var screen=Screen.FromHandle(Handle);
                MaximizedBounds=new Rectangle(screen.WorkingArea.X-screen.Bounds.X,screen.WorkingArea.Y-screen.Bounds.Y,
                                              screen.WorkingArea.Width,screen.WorkingArea.Height);
                WindowState=FormWindowState.Maximized;
            }
        }
        protected override void WndProc(ref Message m) {
            if(initialized && m.Msg==0x02e0 && m.LParam!=IntPtr.Zero && !rescaling) {
                var b=(BoundsPx)Marshal.PtrToStructure(m.LParam,typeof(BoundsPx));
                var next=Rectangle.FromLTRB(b.L,b.T,b.R,b.B);
                var screen=Screen.FromRectangle(next);
                var area=screen.WorkingArea;
                SetMetrics(m.WParam.ToInt32()&65535,area);
                if(WindowState==FormWindowState.Normal) {
                    int w=Math.Min(area.Width,Math.Max(MinimumSize.Width,next.Width));
                    int h=Math.Min(area.Height,Math.Max(MinimumSize.Height,next.Height));
                    Bounds=new Rectangle(Math.Max(area.Left,Math.Min(area.Right-w,next.Left)),
                                         Math.Max(area.Top,Math.Min(area.Bottom-h,next.Top)),w,h);
                }
                Arrange();m.Result=IntPtr.Zero;return;
            }
            base.WndProc(ref m);
            if(initialized && m.Msg==0x84 && WindowState==FormWindowState.Normal) {
                long xy=m.LParam.ToInt64();
                Point at=PointToClient(new Point((short)xy,(short)(xy>>16)));
                bool l=at.X<S(5),r=at.X>=Width-S(5),t=at.Y<S(5),b=at.Y>=Height-S(5);
                int code=l?(t?13:b?16:10):r?(t?14:b?17:11):t?12:b?15:0;
                if(code!=0)m.Result=(IntPtr)code;
            }
        }
        protected override void OnMouseDown(MouseEventArgs e) {
            base.OnMouseDown(e);
            if(e.Button!=MouseButtons.Left || e.Y>=S(61))return;
            if(e.Clicks==2)ToggleMax();
            else if(WindowState==FormWindowState.Normal){ReleaseCapture();SendMessage(Handle,0xa1,(IntPtr)2,IntPtr.Zero);}
        }
        protected override void OnMouseMove(MouseEventArgs e) {
            base.OnMouseMove(e);
            string next=foot.Contains(e.Location)?(Busy?progress:Result)+"\n"+Service.Game:"";
            if(next!=hint){hint=next;tips.SetToolTip(this,next);}
        }
        void Arrange() {
            int w=ClientSize.Width,h=ClientSize.Height,x=S(28);
            SuspendLayout();
            quit.SetBounds(w-S(50),S(6),S(44),S(48));maxi.SetBounds(w-S(94),S(6),S(44),S(48));mini.SetBounds(w-S(138),S(6),S(44),S(48));
            maxi.Glyph=WindowState==FormWindowState.Maximized?"normal":"max";
            maxi.AccessibleName=maxi.Glyph=="max"?"Maximize":"Restore window";tips.SetToolTip(maxi,maxi.AccessibleName);
            drop=new Rectangle(x,S(80),w-2*x,S(94));
            AddFiles.SetBounds(drop.Right-S(140),drop.Y+S(27),S(120),S(40));
            AddFolder.SetBounds(AddFiles.Left-S(141),AddFiles.Top,S(131),AddFiles.Height);
            RefreshList.SetBounds(w-x-S(112),S(195),S(112),S(38));
            UnselectButton.SetBounds(RefreshList.Left-S(155),RefreshList.Top,S(144),RefreshList.Height);
            foot=new Rectangle(0,h-S(91),w,S(91));
            List.SetBounds(x,S(247),w-2*x,foot.Top-S(266));
            Install.SetBounds(w-x-S(179),foot.Top+S(24),S(179),S(43));
            RestoreButton.SetBounds(Install.Left-S(138),Install.Top,S(126),Install.Height);
            notice=new Rectangle(x,foot.Top+S(18),RestoreButton.Left-x-S(18),S(55));
            ResumeLayout(false);Invalidate();
        }
        void OnFilesOver(object sender,DragEventArgs e) {
            bool accept=!Busy && e.Data.GetDataPresent(DataFormats.FileDrop) && (e.AllowedEffect & DragDropEffects.Copy)!=0;
            e.Effect=accept?DragDropEffects.Copy:DragDropEffects.None;
            if(accept!=drag){drag=accept;Invalidate(drop);}
        }
        void PickFiles() {
            using(var dialog=new OpenFileDialog {Title="Add mods",Multiselect=true,CheckFileExists=true,
                RestoreDirectory=true,Filter="Mods and presets|*.zip;*.7z;*.rar;*.upk;*.ini;*.int;*.bik;*.exe|Archives|*.zip;*.7z;*.rar|Unreal packages and movies|*.upk;*.bik|Presets, settings and text|*.ini;*.int|Language setup (data only)|*.exe"}) {
                if(dialog.ShowDialog(this)==DialogResult.OK)AddPaths(dialog.FileNames);
            }
        }
        void PickFolder() {
            using(var dialog=new FolderBrowserDialog {Description="Choose an extracted mod folder.",ShowNewFolderButton=false}) {
                if(dialog.ShowDialog(this)==DialogResult.OK)AddPaths(new[]{dialog.SelectedPath});
            }
        }
        internal void AddPaths(string[] paths) {
            if(Busy || paths==null || paths.Length==0)return;
            Scan(paths,"",false);
        }
        internal Item[] Selected() {return List.Rows.FindAll(delegate(Item x){return List.Chosen.Contains(Library.Id(x));}).ToArray();}
        void UpdateActions() {
            if(!initialized)return;
            AddFiles.Enabled=AddFolder.Enabled=RefreshList.Enabled=RestoreButton.Enabled=!Busy;
            List.Locked=Busy;List.TabStop=!Busy;
            UnselectButton.Enabled=!Busy && List.Chosen.Count>0;
            Install.Enabled=UnselectButton.Enabled && (displayed==null||displayed.RetryNotice==null);
            Invalidate();List.Invalidate();
        }
        static string Compact(string value) {
            if(String.IsNullOrEmpty(value))return "";
            return value.Replace("\r"," ").Replace("\n"," ").Trim();
        }
        internal void Scan(string[] paths,string after,bool clear) {
            if(Busy)return;
            var changed=new HashSet<string>(paths.Select(p=>p.TrimEnd('\\','/')),StringComparer.OrdinalIgnoreCase);
            // Only initialize checks on the first readable scan or after our
            // own transaction. An explicit empty selection must stay empty.
            if(clear)startupExcluded.Clear();
            bool initialize=clear||initialSelection;
            var pending=new HashSet<string>(remembered,StringComparer.OrdinalIgnoreCase);
            var inputs=new List<string>(pending);
            foreach(string path in changed)if(!remembered.Contains(path))inputs.Add(path);
            var keep=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if(!clear)keep.UnionWith(List.Chosen);
            List.Loading=true;
            Run<List<Item>>("Scanning for mods",delegate(Action<string> status) {return Service.ScanPending(inputs.ToArray(),status,pending);},
                delegate(List<Item> rows) {
                    displayed=Service.AtScan;
                    var matched=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    // An entry removed from the shared library in a different
                    // window is not a disconnected drive. Do not recreate its row.
                    if(!Service.LibraryUnavailable&&!Service.LibraryUnsaved){
                        var removed=new HashSet<string>(savedImports,StringComparer.OrdinalIgnoreCase);
                        removed.ExceptWith(Service.SavedImports);
                        removed.ExceptWith(rows.Select(row=>row.Path));
                        foreach(var row in List.Rows.Where(row=>removed.Contains(row.Path)))
                            keep.Remove(Library.Id(row));
                        savedImports=new HashSet<string>(Service.SavedImports,StringComparer.OrdinalIgnoreCase);
                    }
                    else {
                        // A cold start may see only the fallback. Those paths are already known.
                        savedImports.UnionWith(Service.ObservedImports);
                        remembered.ExceptWith(Service.ObservedImports);
                    }
                    var revised=List.Reconcile(rows,keep);
                    // When startup records finally become readable, use the verified
                    // install as a base. Replay only choices that survived validation.
                    var deferred=initialize&&displayed.RetryNotice==null&&keep.Count!=0
                        ? rows.Where(x=>!x.PreviousInstall&&!x.EmptyImport&&keep.Contains(Library.Id(x))).ToArray()
                        : null;
                    string jump=null;active=0;
                    int previous=0,unavailable=0;
                    string replaced="";
                    var additions=new List<Item>();
                    foreach(var row in rows) {
                        if(row.Active)active++;
                        // A historical row describes the installed files only. It
                        // must never select a replacement that reused the path.
                        if(row.PreviousInstall){previous++;continue;}
                        if(row.Active&&initialize&&!startupExcluded.Contains(Library.Id(row))&&!revised.Contains(row.Path))
                            keep.Add(Library.Id(row));
                        // Importing an extracted folder must not reselect archives
                        // inside it that were added separately on an earlier scan.
                        if(changed.Contains(row.Path)) {
                            bool first=matched.Add(row.Path);
                            if(row.Unavailable){if(first)unavailable++;continue;}
                            if(row.Variant==null&&!revised.Contains(row.Path))additions.Add(row);
                            if(jump==null)jump=Library.Id(row);
                        }
                    }
                    // Only genuinely new additions need replay. A locked reimport of a
                    // saved path must respect Forget in another window.
                    if(Service.LibraryUnavailable||Service.LibraryUnsaved)
                        remembered.UnionWith(matched.Where(p=>!savedImports.Contains(p)));
                    else remembered.Clear();
                    if(deferred!=null)foreach(var item in deferred){
                        string note=Library.ApplyChoice(rows,keep,item);
                        if(note!="")replaced=note;
                    }
                    int empty=0,review=0;
                    foreach(var added in additions){
                        if(added.EmptyImport){empty++;continue;}
                        if(added.ReviewRequired){review++;continue;}
                        string note=Library.Choose(rows,keep,added);
                        if(note!="")replaced=note;
                    }
                    initialSelection=initialize&&displayed.RetryNotice!=null;
                    if(!initialSelection)startupExcluded.Clear();
                    List.Replace(rows,keep,jump);
                    Result=replaced!=""?replaced:after;
                    if(jump!=null && rows.Exists(x=>Library.Id(x)==jump && x.Variant!=null))
                        Result="Choose a variant from the imported archive.";
                    if(review>0)Result="Review required for "+review+(review==1?" import. ":" imports. ")+Result;
                    if(empty>0)Result="No supported mod files in "+empty+(empty==1?" import. ":" imports. ")+Result;
                    if(revised.Count>0)
                        Result="Options changed. Review the selection for "+(revised.Count==1?
                            Path.GetFileName(revised.First()):revised.Count+" imports")+". "+Result;
                    if(previous>0 && revised.Count==0)
                        Result="Installed options changed. Review unchecked entries. "+Result;
                    if(unavailable>0)
                        Result=unavailable+(unavailable==1?" import unavailable. ":" imports unavailable. ")+
                            "Check the source and click Refresh. "+Result;
                    int skipped=changed.Count-matched.Count;
                    if(skipped>0 && String.IsNullOrEmpty(after)){
                        if(jump==null)Result=changed.All(Service.Unsupported)?
                            "No mods added. Unsupported file type.":"No mods added. Check the file type and source location.";
                        else Result="Skipped "+skipped+" unsupported or unavailable "+(skipped==1?"item.":"items.")+
                            (String.IsNullOrEmpty(Result)?"":" "+Result);
                    }
                    if(!String.IsNullOrEmpty(Service.ScanNotice))Result=Service.ScanNotice+" "+Result;
                    if(Service.LibraryUnsaved)
                        Result="Library.txt changed or is read-only. Close other programs and click Refresh to save imports. "+Result;
                    UpdateActions();
                },false);
        }
        void Run<T>(string name,Func<Action<string>,T> work,Action<T> done,bool rescanOnError) {
            if(Busy)return;
            Busy=true;task=name;progress="";pulse=0;Result="";
            UpdateActions();timer.Start();
            ThreadPool.QueueUserWorkItem(delegate {
                T result=default(T);Exception error=null;
                try {result=work(delegate(string s){progress=s??"";});}
                catch(Exception ex){error=ex;}
                try {
                    BeginInvoke((MethodInvoker)delegate {
                        if(IsDisposed)return;
                        timer.Stop();Busy=false;List.Loading=false;UpdateActions();
                        if(error==null){done(result);return;}
                        Result=name+" stopped.";
                        Problem("Mod loader",error.Message);
                        if(rescanOnError)Scan(new string[0],Result,false);
                    });
                }catch(InvalidOperationException){}
            });
        }
        void Review() {
            if(Busy)return;
            if(displayed!=null&&displayed.RetryNotice!=null){
                Result=displayed.RetryNotice;Invalidate();return;
            }
            var chosen=Selected();if(chosen.Length==0)return;
            bool confirmed=false;
            var batch=new Service.Batch(chosen,(options,reason)=>
                (Item)Invoke((Func<Item>)delegate{
                    string prior=progress;progress="Waiting for your choice";
                    try{
                        var omit=AskSkip(options,reason);
                        // A staging conflict can change the selection after Review.
                        // Before Review, the normal deactivation list covers this.
                        if(confirmed&&omit!=null&&omit.Active&&!Confirm("Deactivate installed mod?",
                            "Skipping this mod will deactivate its installed version."+Environment.NewLine+
                            Service.Label(omit,List.Rows)+Environment.NewLine+Environment.NewLine+
                            "Continue without it? Cancel keeps your current setup."))return null;
                        return omit;
                    }finally{progress=prior;}
                }),displayed);
            Run<string>("Checking selection",delegate(Action<string> status){return batch.Review(status);},
                delegate(string summary) {
                    if(summary==null){Result="Installation cancelled. No files changed.";Invalidate();return;}
                    chosen=batch.Items;
                    if(batch.Skipped.Count>0)summary+="\r\n\r\nSkipped for this install\r\n"+String.Join("\r\n",batch.Skipped);
                    var off=List.Rows.Where(m=>m.Active&&!chosen.Contains(m)).ToArray();
                    if(off.Length>0){
                        summary+="\r\n\r\nThis will deactivate "+off.Length+(off.Length==1?" installed option.":" installed options.")+
                            "\r\n"+String.Join("\r\n",off.OrderByDescending(m=>m.PreviousInstall).Take(4).Select(m=>Service.Label(m,List.Rows)));
                        if(off.Length>4)summary+="\r\nPlus "+(off.Length-4)+" more.";
                    }
                    string ask="Install "+chosen.Length+(chosen.Length==1?" selected mod?":" selected mods?")+"\r\n\r\n"+summary+
                        "\r\n\r\nGame folder\r\n"+Service.Game;
                    if(!Confirm("Review installation",ask)){Result="Install cancelled.";Invalidate();return;}
                    confirmed=true;
                    Run<string>("Installing mods",delegate(Action<string> status){return batch.Install(status);},
                        delegate(string text){
                            if(text==null){Result="Installation cancelled. No files changed.";Invalidate();return;}
                            if(String.IsNullOrWhiteSpace(text))text="Installation complete.";
                            if(batch.Skipped.Count>0){
                                ShowSkipped(text,batch.Skipped.ToArray());
                                text+=" Skipped "+batch.Skipped.Count+".";
                            }
                            Scan(new string[0],text,true);
                        },true);
                },false);
        }
        void ReviewRestore() {
            if(Busy)return;
            var expected=displayed;
            string line=active==0?"":("\r\n\r\n"+active+(active==1?" mod marked as installed":" mods marked as installed"));
            if(!Confirm("Restore previous setup","Restore the backed-up game files?"+line+"\r\n\r\nGame folder\r\n"+Service.Game))return;
            Run<string>("Restoring files",delegate(Action<string> status){return Service.RestoreChecked(status,expected);},
                delegate(string text){Scan(new string[0],String.IsNullOrWhiteSpace(text)?"Restore complete.":text,true);},true);
        }
        protected override void OnPaint(PaintEventArgs e) {
            base.OnPaint(e);if(!initialized || rescaling || section==null)return;
            Graphics g=e.Graphics;int w=ClientSize.Width,h=ClientSize.Height,x=S(28);
            PaintKit.Fill(g,new Rectangle(0,0,w,S(60)),PaintKit.Header);
            PaintKit.Fill(g,new Rectangle(0,S(60),w,1),PaintKit.Stroke);
            PaintKit.Glyph(g,"logo",new Rectangle(x,S(17),S(26),S(26)),PaintKit.White);
            PaintKit.Text(g,"Spec Ops: The Line",brand,new Rectangle(x+S(40),0,S(190),S(60)),PaintKit.White);
            PaintKit.Fill(g,new Rectangle(x+S(221),S(21),1,S(19)),PaintKit.C(78));
            PaintKit.Text(g,"Mod loader",button,new Rectangle(x+S(240),0,S(150),S(60)),PaintKit.Soft);
            PaintKit.Fill(g,drop,drag?PaintKit.Hover:PaintKit.Header);
            PaintKit.Outline(g,drop,drag?PaintKit.White:PaintKit.C(85),!drag);
            PaintKit.Glyph(g,"drop",new Rectangle(x+S(23),drop.Y+S(33),S(28),S(28)),PaintKit.White);
            int left=x+S(69),room=AddFolder.Left-left-S(12);
            PaintKit.Text(g,drag?"Release to add mods":"Drop mods here",body,new Rectangle(left,drop.Y+S(21),room,S(26)),PaintKit.White);
            PaintKit.Text(g,"ZIP, 7Z, RAR, UPK, INI, INT or folders",caption,new Rectangle(left,drop.Y+S(47),room,S(23)),PaintKit.Soft);
            PaintKit.Text(g,"Mod library",section,new Rectangle(x,S(191),S(134),S(44)),PaintKit.White);
            string count=List.Rows.Count(m=>!m.Unavailable&&!m.EmptyImport&&!m.PreviousInstall)+" available    /    "+active+" installed";
            PaintKit.Text(g,count,caption,new Rectangle(x+S(136),S(196),S(240),S(39)),PaintKit.Soft);
            PaintKit.Fill(g,foot,PaintKit.Header);
            PaintKit.Fill(g,new Rectangle(0,foot.Top,w,1),PaintKit.Stroke);
            string phase=progress;
            int percent=Busy?PhasePercent(phase):-1;
            if(Busy){
                var track=new Rectangle(x,foot.Top+S(7),w-2*x,Math.Max(4,S(5)));
                PaintKit.Fill(g,track,PaintKit.C(65));
                int width=percent<0?track.Width/5:(int)Math.Round(track.Width*percent/100d);
                int offset=percent<0?(int)((track.Width-width)*(.5-.5*Math.Cos(pulse*Math.PI/18))):0;
                PaintKit.Fill(g,new Rectangle(track.Left+offset,track.Top,width,track.Height),Color.White);
            }
            string primary=Busy?task+"…":!String.IsNullOrWhiteSpace(Result)?Compact(Result):
                (List.Chosen.Count==0?"Select mods to install":List.Chosen.Count+(List.Chosen.Count==1?" mod selected":" mods selected"));
            string secondary=Busy && phase.Length>0?Compact(phase):Service.Game;
            if(percent>=0)primary+="    "+percent+"%";
            PaintKit.Text(g,primary,body,new Rectangle(notice.X,notice.Y,notice.Width,S(27)),PaintKit.White);
            PaintKit.Text(g,secondary,caption,new Rectangle(notice.X,notice.Y+S(27),notice.Width,S(23)),PaintKit.Soft,TextFormatFlags.PathEllipsis);
            PaintKit.Outline(g,new Rectangle(0,0,w,h),PaintKit.Stroke);
        }
        protected override void OnFormClosing(FormClosingEventArgs e) {
            if(Busy && e.CloseReason==CloseReason.UserClosing) {
                e.Cancel=true;
                Problem("Operation in progress","Please wait until the current operation finishes. You can minimize this window.");
            }
            base.OnFormClosing(e);
        }
        protected override void Dispose(bool disposing) {
            if(disposing){timer.Dispose();tips.Dispose();foreach(var font in faces)font.Dispose();}
            base.Dispose(disposing);
        }
    }
}

namespace LineLoader {
    using System;
    using System.Drawing;
    using System.Linq;
    using System.Windows.Forms;

    internal static class Conflict {
        internal static Item Choose(IWin32Window owner,Item[] options,string reason) {
            if(options==null || options.Length==0)return null;
            var names=options.Select(i=>String.IsNullOrWhiteSpace(i.Title)?i.Path:i.Title).ToArray();
            for(int n=0;n<names.Length;n++)
                if(options.Count(i=>String.Equals(i.Title,options[n].Title,StringComparison.OrdinalIgnoreCase))>1)
                    names[n]+="    /    "+options[n].Path;
            using(var view=new Sheet(owner,reason,names,true)) {
                if(view.ShowDialog(owner)!=DialogResult.OK || view.Mods.SelectedIndex<0)return null;
                return options[view.Mods.SelectedIndex];
            }
        }

        internal static void Summary(IWin32Window owner,string result,string[] skipped) {
            using(var view=new Sheet(owner,result,skipped??new string[0],false))view.ShowDialog(owner);
        }

        sealed class Sheet : Form {
            internal readonly ListBox Mods=new ListBox();
            readonly Font body,heading;
            readonly float scale;
            int S(int n){return (int)Math.Round(scale*n);}
            Button ActionButton(string title,int right,int width,int tab) {
                var b=new Button{Text=title,TabIndex=tab,UseMnemonic=false,FlatStyle=FlatStyle.Flat,
                    ForeColor=PaintKit.White,BackColor=PaintKit.Card,Anchor=AnchorStyles.Bottom|AnchorStyles.Right,
                    Bounds=new Rectangle(ClientSize.Width-S(right+width),ClientSize.Height-S(62),S(width),S(40))};
                b.FlatAppearance.BorderColor=PaintKit.Faint;
                b.FlatAppearance.MouseOverBackColor=PaintKit.Hover;
                Controls.Add(b);return b;
            }
            internal Sheet(IWin32Window owner,string reason,string[] names,bool choosing) {
                Text="Spec Ops: The Line   /   Mod loader";
                ShowIcon=false;ShowInTaskbar=false;MinimizeBox=false;
                StartPosition=FormStartPosition.CenterParent;AutoScaleMode=AutoScaleMode.None;
                BackColor=PaintKit.Back;ForeColor=PaintKit.White;
                var parent=owner as Control;
                var area=Screen.FromControl(parent??this).WorkingArea;
                using(var g=(parent??this).CreateGraphics())scale=Math.Max(1,Math.Min(g.DpiX/96f,Math.Min(area.Width/540f,area.Height/425f)));
                body=PaintKit.Type(S(15),false);heading=PaintKit.Type(S(22),true);Font=body;
                MinimumSize=new Size(S(510),S(400));
                ClientSize=new Size(Math.Min(S(710),area.Width-S(56)),Math.Min(S(462),area.Height-S(70)));
                int x=S(24),w=ClientSize.Width-2*x;
                var wide=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
                Controls.Add(new Label{Text=choosing?"These mods conflict":"Installation summary",Font=heading,
                    Bounds=new Rectangle(x,S(18),w,S(35)),Anchor=wide});
                var detail=new TextBox{ReadOnly=true,Multiline=true,BorderStyle=BorderStyle.None,
                    BackColor=BackColor,ForeColor=PaintKit.Soft,ScrollBars=ScrollBars.Vertical,
                    AccessibleName=choosing?"Conflict details":"Installation result",TabIndex=3,
                    Bounds=new Rectangle(x,S(63),w,S(75)),Anchor=wide,
                    Text=(reason??"").Replace("\r\n","\n").Replace("\n","\r\n")};
                Controls.Add(detail);
                string label=choosing?"Select a mod to skip":"Skipped mods ("+names.Length+")";
                Controls.Add(new Label{Text=label,Bounds=new Rectangle(x,S(151),w,S(26)),Anchor=wide});
                Mods.AccessibleName=label;Mods.TabIndex=1;Mods.IntegralHeight=false;
                Mods.BackColor=PaintKit.Card;Mods.ForeColor=PaintKit.White;Mods.BorderStyle=BorderStyle.None;
                Mods.DrawMode=DrawMode.OwnerDrawFixed;Mods.ItemHeight=S(36);Mods.HorizontalScrollbar=true;
                Mods.Bounds=new Rectangle(x,S(182),w,ClientSize.Height-S(266));Mods.Anchor=wide|AnchorStyles.Bottom;
                Mods.DrawItem+=DrawName;
                Controls.Add(Mods);
                foreach(string name in names) {
                    var text=(name??"").Replace('\r',' ').Replace('\n',' ');
                    Mods.Items.Add(text);
                    int width=TextRenderer.MeasureText(text,body,Size.Empty,TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix).Width;
                    Mods.HorizontalExtent=Math.Max(Mods.HorizontalExtent,width+S(26));
                }
                Mods.SelectedIndex=-1;
                var close=ActionButton(choosing?"Cancel":"Close",choosing?216:24,110,0);
                close.DialogResult=DialogResult.Cancel;CancelButton=close;AcceptButton=close;ActiveControl=close;
                if(choosing){
                    var skip=ActionButton("Skip and continue",24,180,2);
                    skip.DialogResult=DialogResult.OK;skip.Enabled=false;
                    Mods.SelectedIndexChanged+=delegate{skip.Enabled=Mods.SelectedIndex>=0;};
                }
            }
            void DrawName(object sender,DrawItemEventArgs e) {
                if(e.Index<0 || e.Index>=Mods.Items.Count)return;
                bool selected=(e.State&DrawItemState.Selected)!=0;
                PaintKit.Fill(e.Graphics,e.Bounds,selected?PaintKit.White:PaintKit.Card);
                var line=Rectangle.Inflate(e.Bounds,-S(11),0);
                PaintKit.Text(e.Graphics,(string)Mods.Items[e.Index],body,line,selected?PaintKit.Black:PaintKit.White);
                if((e.State&DrawItemState.Focus)!=0)e.DrawFocusRectangle();
            }
            protected override void Dispose(bool disposing) {
                base.Dispose(disposing);
                if(disposing){body.Dispose();heading.Dispose();}
            }
        }
    }
}
