using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace KartOnar
{
    // Simgeler bileşeni tanımlar. Durum renkleri sağdaki rozetlere aittir.
    internal sealed class BilesenSimgesi : Control
    {
        private readonly string kimlik;

        internal BilesenSimgesi(string kimlik)
        {
            this.kimlik = kimlik;
            Anchor = AnchorStyles.Left;
            Margin = new Padding(4, 3, 6, 3);
            TabStop = false;
            SetStyle(ControlStyles.Selectable, false);
            DoubleBuffered = true;
            Olcekle();
        }

        private void Olcekle()
        {
            int kenar = 38 * DeviceDpi / 96;
            Size = new Size(kenar, kenar);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Olcekle();
        }

        protected override void OnDpiChangedAfterParent(EventArgs e)
        {
            base.OnDpiChangedAfterParent(e);
            Olcekle();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float olcek = Math.Min(Width, Height) / 40f;
            if (olcek <= 0) return;
            g.ScaleTransform(olcek, olcek);
            var renk = Renk(kimlik);
            using (var zemin = new SolidBrush(Color.FromArgb(24, renk)))
            using (var dolgu = new SolidBrush(renk))
            using (var kalem = new Pen(renk, 2) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (var beyaz = new Pen(Color.White, 1.7f))
            {
                Kutu(g, zemin, 0, 0, 40, 40, 10);
                switch (kimlik)
                {
                    case "CP210x":
                        for (int i = 14; i <= 26; i += 4)
                        {
                            g.DrawLine(kalem, i, 9, i, 31);
                            g.DrawLine(kalem, 9, i, 31, i);
                        }
                        Kutu(g, dolgu, 11, 11, 18, 18, 3);
                        g.DrawRectangle(beyaz, 15, 15, 10, 10);
                        g.FillEllipse(Brushes.White, 17, 17, 3, 3);
                        break;
                    case "CH340":
                        g.DrawRectangle(kalem, 14, 8, 12, 9);
                        g.DrawLine(kalem, 18, 12, 18, 13);
                        g.DrawLine(kalem, 22, 12, 22, 13);
                        Kutu(g, dolgu, 11, 16, 18, 11, 3);
                        g.DrawLine(beyaz, 15, 21, 25, 21);
                        g.DrawLine(kalem, 20, 27, 20, 32);
                        break;
                    case "arduino-ide":
                        kalem.Width = 3;
                        g.DrawBezier(kalem, 20, 20, 3, -4, 3, 44, 20, 20);
                        g.DrawBezier(kalem, 20, 20, 37, -4, 37, 44, 20, 20);
                        kalem.Width = 1.6f;
                        g.DrawLine(kalem, 10, 20, 14, 20);
                        g.DrawLine(kalem, 26, 20, 30, 20);
                        g.DrawLine(kalem, 28, 18, 28, 22);
                        break;
                    case "deneyap:esp32":
                        Kutu(g, dolgu, 12, 7, 16, 26, 3);
                        for (int y = 12; y <= 28; y += 4) g.DrawLine(kalem, 10, y, 30, y);
                        g.DrawLines(beyaz, new[] { new Point(15, 14), new Point(15, 10), new Point(19, 10),
                            new Point(19, 14), new Point(23, 14), new Point(23, 10), new Point(25, 10) });
                        Kutu(g, Brushes.White, 15, 17, 10, 9, 1);
                        g.FillRectangle(Brushes.White, 18, 29, 4, 3);
                        break;
                    case "arduino:avr":
                        Kutu(g, dolgu, 9, 10, 24, 20, 3);
                        g.DrawLine(beyaz, 15, 13, 29, 13);
                        g.DrawLine(beyaz, 15, 27, 29, 27);
                        g.FillRectangle(Brushes.White, 17, 19, 12, 5);
                        g.FillEllipse(Brushes.White, 25, 15, 3, 3);
                        g.FillRectangle(Brushes.White, 7, 14, 6, 6);
                        g.DrawRectangle(kalem, 7, 14, 6, 6);
                        g.FillRectangle(dolgu, 7, 24, 5, 4);
                        break;
                    case "kutuphaneler":
                        Kutu(g, dolgu, 8, 10, 6, 21, 1);
                        Kutu(g, dolgu, 16, 8, 6, 23, 1);
                        g.DrawLine(beyaz, 9, 15, 13, 15);
                        g.DrawLine(beyaz, 17, 26, 21, 26);
                        g.TranslateTransform(24, 12);
                        g.RotateTransform(-15);
                        Kutu(g, dolgu, 0, 0, 6, 20, 1);
                        g.DrawLine(beyaz, 1, 4, 5, 4);
                        break;
                    case "disk":
                        g.DrawLines(kalem, new[] { new Point(8, 22), new Point(12, 11), new Point(28, 11), new Point(32, 22) });
                        Kutu(g, dolgu, 7, 20, 26, 10, 3);
                        g.DrawLine(beyaz, 11, 25, 20, 25);
                        g.FillEllipse(Brushes.White, 26, 23.5f, 3, 3);
                        break;
                    case "cakisim":
                        g.DrawRectangle(kalem, 8, 9, 17, 15);
                        g.DrawLine(kalem, 8, 13, 25, 13);
                        Kutu(g, dolgu, 15, 16, 18, 15, 2);
                        g.DrawLine(beyaz, 17, 20, 31, 20);
                        break;
                    case "port":
                        Kutu(g, dolgu, 7, 11, 26, 15, 5);
                        for (int x = 12; x <= 28; x += 4) g.FillEllipse(Brushes.White, x - 1, 15, 2.5f, 2.5f);
                        for (int x = 14; x <= 26; x += 4) g.FillEllipse(Brushes.White, x - 1, 20, 2.5f, 2.5f);
                        g.DrawLine(kalem, 16, 30, 24, 30);
                        break;
                    default:
                        g.DrawRectangle(kalem, 8, 10, 24, 17);
                        g.DrawLine(kalem, 20, 27, 20, 31);
                        g.DrawLine(kalem, 14, 31, 26, 31);
                        break;
                }
            }
        }

        private static Color Renk(string kimlik)
        {
            switch (kimlik)
            {
                case "CP210x": return Color.FromArgb(54, 96, 190);
                case "CH340": return Color.FromArgb(104, 78, 181);
                case "arduino-ide": return Color.FromArgb(0, 130, 139);
                case "deneyap:esp32": return Color.FromArgb(175, 55, 79);
                case "arduino:avr": return Color.FromArgb(0, 112, 158);
                case "kutuphaneler": return Color.FromArgb(157, 89, 26);
                case "cakisim": return Color.FromArgb(90, 83, 160);
                default: return Color.FromArgb(64, 94, 122);
            }
        }

        private static void Kutu(Graphics g, Brush firca, int x, int y, int w, int h, int r)
        {
            int d = 2 * r;
            using (var yol = new GraphicsPath())
            {
                yol.AddArc(x, y, d, d, 180, 90);
                yol.AddArc(x + w - d, y, d, d, 270, 90);
                yol.AddArc(x + w - d, y + h - d, d, d, 0, 90);
                yol.AddArc(x, y + h - d, d, d, 90, 90);
                yol.CloseFigure();
                g.FillPath(firca, yol);
            }
        }
    }
}
