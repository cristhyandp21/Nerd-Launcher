using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

internal sealed partial class Dashboard
{
    private sealed class SkinPreview : Control
    {
        private Bitmap texture;
        private bool slim,walking,drag;
        private int lastX,lastY;
        private double yaw=.55,pitch=.16;
        private readonly Timer timer=new Timer{Interval=33};
        private readonly System.Diagnostics.Stopwatch clock=System.Diagnostics.Stopwatch.StartNew();
        private struct V{internal double X,Y,Z;internal V(double x,double y,double z){X=x;Y=y;Z=z;}}
        private sealed class Face{internal V[] Points;internal Rectangle UV;internal double Depth;internal bool Flip;internal float Light;}
        internal SkinPreview(int width)
        {
            Size=new Size(width,352);BackColor=Nav;Cursor=Cursors.SizeAll;AccessibleName="Prévia 3D da skin. Arraste para girar.";
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
            timer.Tick+=(s,e)=>Invalidate();
        }
        internal void SetSkin(byte[] png,bool model){var old=texture;texture=png==null?null:SkinService.Decode(png);slim=model;if(old!=null)old.Dispose();Invalidate();}
        internal void SetModel(bool model){slim=model;Invalidate();}
        internal void Walk(bool value){walking=value;if(value&&Visible&&MotionEnabled)timer.Start();else timer.Stop();Invalidate();}
        internal void ResetView(){yaw=.55;pitch=.16;Invalidate();}
        protected override void OnVisibleChanged(EventArgs e){base.OnVisibleChanged(e);if(Visible&&walking&&MotionEnabled)timer.Start();else timer.Stop();}
        protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);if(e.Button==MouseButtons.Left){drag=true;lastX=e.X;lastY=e.Y;Capture=true;}}
        protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);if(drag){yaw+=(e.X-lastX)*.018;pitch=Math.Max(-.65,Math.Min(.65,pitch+(e.Y-lastY)*.012));lastX=e.X;lastY=e.Y;Invalidate();}}
        protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);drag=false;Capture=false;}
        protected override void OnMouseCaptureChanged(EventArgs e){base.OnMouseCaptureChanged(e);if(!Capture)drag=false;}
        private V Project(V v){double x=v.X*Math.Cos(yaw)+v.Z*Math.Sin(yaw),z=v.Z*Math.Cos(yaw)-v.X*Math.Sin(yaw);return new V(x,v.Y*Math.Cos(pitch)+z*Math.Sin(pitch),z*Math.Cos(pitch)-v.Y*Math.Sin(pitch));}
        private void Box(List<Face> faces,double x,double y,double z,int w,int h,int d,int u,int v,double extra,double swing,bool mirror=false)
        {
            double l=x-extra,r=x+w+extra,t=y-extra,b=y+h+extra,f=z+d+extra,k=z-extra;
            V[] q={new V(l,t,f),new V(r,t,f),new V(l,b,f),new V(r,b,f),new V(l,t,k),new V(r,t,k),new V(l,b,k),new V(r,b,k)};
            int[][] corners={new[]{0,1,2,3},new[]{5,4,7,6},new[]{4,0,6,2},new[]{1,5,3,7},new[]{4,5,0,1},new[]{2,3,6,7}};
            Rectangle[] uv={new Rectangle(u+d,v+d,w,h),new Rectangle(u+2*d+w,v+d,w,h),new Rectangle(u,v+d,d,h),new Rectangle(u+d+w,v+d,d,h),new Rectangle(u+d,v,w,d),new Rectangle(u+d+w,v,w,d)};
            for(int i=0;i<6;i++){
                var pts=corners[i].Select(j=>{
                    V a=q[j];double yy=a.Y-y,zz=a.Z-(z+d/2.0);
                    return Project(new V(a.X,y+yy*Math.Cos(swing)-zz*Math.Sin(swing),z+d/2.0+yy*Math.Sin(swing)+zz*Math.Cos(swing)));
                }).ToArray();
                double cross=(pts[1].X-pts[0].X)*(pts[2].Y-pts[0].Y)-(pts[1].Y-pts[0].Y)*(pts[2].X-pts[0].X);
                if(cross<=.00001)continue;
                int face=mirror&&i==2?3:mirror&&i==3?2:i;
                faces.Add(new Face{Points=pts,UV=uv[face],Depth=pts.Average(a=>a.Z),Flip=mirror,Light=i==4?1f:i==0?.96f:i==2?.78f:i==3?.83f:i==1?.9f:.65f});
            }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;g.Clear(Nav);g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var brush=new SolidBrush(Color.FromArgb(39,47,67)))g.FillEllipse(brush,Width/2-52,Height-42,104,17);
            if(texture==null){TextRenderer.DrawText(g,"Importe ou carregue sua skin",Font,ClientRectangle,Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);return;}
            var faces=new List<Face>();bool modern=texture.Height==64;int arm=slim&&modern?3:4;
            double walk=walking&&MotionEnabled?Math.Sin(clock.Elapsed.TotalSeconds*6)*.48:0;
            Box(faces,-4,-16,-4,8,8,8,0,0,0,0);Box(faces,-4,-16,-4,8,8,8,32,0,.45,0);
            Box(faces,-4,-8,-2,8,12,4,16,16,0,0);
            Box(faces,-4-arm,-8,-2,arm,12,4,40,16,0,walk);
            Box(faces,4,-8,-2,arm,12,4,modern?32:40,modern?48:16,0,-walk,!modern);
            Box(faces,-4,4,-2,4,12,4,0,16,0,-walk);
            Box(faces,0,4,-2,4,12,4,modern?16:0,modern?48:16,0,walk,!modern);
            if(modern){
                Box(faces,-4,-8,-2,8,12,4,16,32,.23,0);
                Box(faces,-4-arm,-8,-2,arm,12,4,40,32,.23,walk);
                Box(faces,4,-8,-2,arm,12,4,48,48,.23,-walk);
                Box(faces,-4,4,-2,4,12,4,0,32,.23,-walk);
                Box(faces,0,4,-2,4,12,4,0,48,.23,walk);
            }
            float scale=Math.Min((Width-24)/25f,(Height-54)/37f);
            if(scale<=0)return;
            g.InterpolationMode=InterpolationMode.NearestNeighbor;g.PixelOffsetMode=PixelOffsetMode.Half;
            foreach(var face in faces.OrderBy(a=>a.Depth)){
                var pts=face.Points.Take(3).Select(a=>new PointF(Width/2f+(float)a.X*scale,Height/2f-10+(float)a.Y*scale)).ToArray();
                if(face.Flip){var a=pts[0];var b=pts[1];var c=pts[2];pts=new[]{b,a,new PointF(b.X+c.X-a.X,b.Y+c.Y-a.Y)};}
                using(var attrs=new System.Drawing.Imaging.ImageAttributes()){
                    var colors=new System.Drawing.Imaging.ColorMatrix();
                    colors.Matrix00=colors.Matrix11=colors.Matrix22=face.Light;
                    attrs.SetColorMatrix(colors);
                    g.DrawImage(texture,pts,face.UV,GraphicsUnit.Pixel,attrs);
                }
            }
        }
        protected override void Dispose(bool disposing){if(disposing){timer.Stop();timer.Dispose();if(texture!=null)texture.Dispose();}base.Dispose(disposing);}
    }
}
