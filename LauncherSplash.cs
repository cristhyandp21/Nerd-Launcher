using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

internal sealed class LauncherSplash : Form
{
    private readonly Stream source;
    private readonly Image animation;
    private readonly Timer timer = new Timer { Interval = 15 };
    private readonly Stopwatch clock = new Stopwatch();
    private readonly int[] frameEnds;
    private int frame; private const int LoadingMs = 3800; private long elapsedMs;
    internal LauncherSplash()
    {
        source = Assembly.GetExecutingAssembly().GetManifestResourceStream("Rn_Team_Animada.gif");
        if (source == null) throw new InvalidDataException("Animação de abertura ausente.");
        animation = Image.FromStream(source, false, true);
        int count = animation.GetFrameCount(FrameDimension.Time);
        var delays = animation.GetPropertyItem(0x5100).Value;
        frameEnds = new int[count];
        int total = 0;
        for (int i=0;i<count;i++) {
            int delay = i*4+3 < delays.Length ? BitConverter.ToInt32(delays,i*4)*10 : 100;
            total += Math.Max(20, delay);
            frameEnds[i] = total;
        }
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.None;
        int side = Math.Min(480, Math.Min(Screen.PrimaryScreen.WorkingArea.Width-40,Screen.PrimaryScreen.WorkingArea.Height-40));
        ClientSize = new Size(side,side);
        BackColor = Color.FromArgb(2,2,10);
        ShowInTaskbar = false;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque, true);
        timer.Tick += Advance;
        Shown += (s,e) => { clock.Restart(); timer.Start(); };
    }
    private void Advance(object sender, EventArgs e)
    {
        elapsedMs = clock.ElapsedMilliseconds;
        if (elapsedMs >= LoadingMs + 320) { timer.Stop(); Close(); return; }
        if (elapsedMs >= LoadingMs + 120) Opacity = Math.Max(.04,1-(elapsedMs-LoadingMs-120)/200.0);
        long gifTime = Math.Min(frameEnds[frameEnds.Length-1]-1, elapsedMs * frameEnds[frameEnds.Length-1] / LoadingMs);
        int next = frame;
        while (next+1 < frameEnds.Length && gifTime >= frameEnds[next]) next++;
        if (next != frame) { frame=next; animation.SelectActiveFrame(FrameDimension.Time,frame); }
        Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e) { Render(e.Graphics,ClientRectangle); }
    private void Render(Graphics g, Rectangle bounds)
    {
        g.Clear(BackColor);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(animation,bounds,0,0,animation.Width,animation.Height,GraphicsUnit.Pixel);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float progress = Math.Min(1f,elapsedMs/(float)LoadingMs);
        int left = (int)(bounds.Width*.16f), width=(int)(bounds.Width*.68f), y=(int)(bounds.Height*.91f);
        using (var font=new Font("Segoe UI",10,FontStyle.Regular))
            TextRenderer.DrawText(g, "INICIANDO NERD LAUNCHER  ·  " + (int)(progress*100) + "%", font, new Rectangle(0,y-30,bounds.Width,24), Color.FromArgb(181,196,225), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        var track=new Rectangle(left,y,width,6);
        using (var brush=new SolidBrush(Color.FromArgb(34,42,63))) g.FillRectangle(brush,track);
        int filled=(int)Math.Round(width*progress);
        if (filled>0) {
            using (var gradient=new LinearGradientBrush(track,Color.FromArgb(36,210,255),Color.FromArgb(193,53,255),0f)) g.FillRectangle(gradient,left,y,filled,6);
            using (var light=new SolidBrush(Color.FromArgb(140,240,250,255))) g.FillRectangle(light,left+Math.Max(0,filled-3),y,Math.Min(3,filled),6);
        }
    }
    internal static void ShowIntro()
    {
        if (SystemInformation.HighContrast) return;
        using (var splash = new LauncherSplash()) splash.ShowDialog();
    }
    internal static void ExportPreview()
    {
        using (var splash = new LauncherSplash())
        {
            if (splash.frameEnds.Length != 44) throw new InvalidDataException("GIF original não contém os 44 quadros esperados.");
            using (var image = new Bitmap(480,480))
            using (var g = Graphics.FromImage(image)) {
                splash.animation.SelectActiveFrame(FrameDimension.Time,0);
                splash.Render(g,new Rectangle(0,0,480,480));
                image.Save("nerd-splash-preview.png",ImageFormat.Png);
                splash.elapsedMs=1900; splash.animation.SelectActiveFrame(FrameDimension.Time,22);
                splash.Render(g,new Rectangle(0,0,480,480));
                image.Save("nerd-splash-frame22.png",ImageFormat.Png);
            }
        }
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { timer.Stop(); timer.Dispose(); animation.Dispose(); source.Dispose(); }
        base.Dispose(disposing);
    }
}
