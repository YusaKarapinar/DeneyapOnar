using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace DeneyapOnar
{
    internal sealed class AnaPencere : Form
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.Run(new AnaPencere());
        }

        private readonly TableLayoutPanel liste = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, AutoScroll = true, ColumnCount = 4, RowCount = 0,
            CellBorderStyle = TableLayoutPanelCellBorderStyle.Single
        };
        private readonly Button kopyala = new Button { Text = "Logu kopyala", AutoSize = true, Enabled = false };
        private readonly Label bilgi = new Label { Text = "Teşhis çalışıyor…", AutoSize = true, Padding = new Padding(6) };
        private string log;

        private AnaPencere()
        {
            Text = "DeneyapOnar • Kurulum teşhisi";
            Font = SystemFonts.MessageBoxFont;
            MinimumSize = new Size(720, 340);
            Size = new Size(900, 420);
            liste.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 145));
            liste.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
            liste.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            liste.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
            SatirEkle("Kontrol", "Durum", "Açıklama", SystemColors.Control, true);
            var alt = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
            alt.Controls.Add(new Button { Text = "Hepsini onar", Enabled = false, AutoSize = true });
            alt.Controls.Add(kopyala);
            alt.Controls.Add(bilgi);
            Controls.Add(liste);
            Controls.Add(alt);
            kopyala.Click += (s, e) =>
            {
                try { Clipboard.SetText(log); bilgi.Text = "Log kopyalandı."; }
                catch (System.Runtime.InteropServices.ExternalException) { bilgi.Text = "Pano meşgul. Tekrar deneyin."; }
            };
            Shown += async (s, e) =>
            {
                var satirlar = await Task.Run(Teshis);
                if (IsDisposed) return;
                var metin = new StringBuilder().AppendLine(DateTime.Now.ToString("s") + " " + Environment.MachineName);
                foreach (var satir in satirlar)
                {
                    var sonuc = satir.Value;
                    var durum = sonuc.Durum == Durum.Uyari ? "Uyarı" : sonuc.Durum.ToString();
                    SatirEkle(satir.Key, durum, sonuc.Mesaj, sonuc.Durum == Durum.Tamam ? Color.Honeydew
                        : sonuc.Durum == Durum.Hata ? Color.MistyRose : Color.LemonChiffon);
                    metin.AppendLine($"{satir.Key} | {durum} | {sonuc.Mesaj}");
                }
                log = metin.ToString();
                kopyala.Enabled = true;
                try
                {
                    var dizin = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                        "DeneyapOnar", "logs");
                    Directory.CreateDirectory(dizin);
                    File.WriteAllText(Path.Combine(dizin, $"{DateTime.Now:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}.log"), log, Encoding.UTF8);
                    bilgi.Text = "Teşhis tamamlandı. Log kaydedildi.";
                }
                catch (Exception hata) { bilgi.Text = "Log yazılamadı."; MessageBox.Show(hata.Message, Text); }
            };
        }

        private void SatirEkle(string ad, string durum, string mesaj, Color renk, bool baslik = false)
        {
            int satir = liste.RowCount++;
            liste.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var metinler = new[] { ad, durum, mesaj, "İşlem" };
            for (int i = 0; i < (baslik ? 4 : 3); i++)
            {
                liste.Controls.Add(new Label
                {
                    Text = metinler[i], AutoSize = true, Dock = DockStyle.Fill,
                    MinimumSize = new Size(0, 38), Margin = Padding.Empty,
                    Padding = new Padding(6), BackColor = renk, UseMnemonic = false,
                    TextAlign = ContentAlignment.MiddleLeft
                }, i, satir);
            }
            if (!baslik)
                liste.Controls.Add(new Button { Text = "Onar", Dock = DockStyle.Fill, Enabled = false }, 3, satir);
        }

        private static Dictionary<string, Sonuc> Teshis()
        {
            var m = Manifest.Oku();
            var sistem = new WindowsSistem();
            var kontroller = new IKontrol[] {
                new SurucuKontrol(sistem, "CP210x"), new SurucuKontrol(sistem, "CH340"),
                new PortKontrol(sistem, m), new IdeKontrol(sistem, m.Bul("arduino-ide").version),
                new PaketKontrol(sistem, m.Bul("deneyap:esp32")), new PaketKontrol(sistem, m.Bul("arduino:avr"))
            };
            var sonuc = new Dictionary<string, Sonuc>();
            foreach (var kontrol in kontroller)
            {
                try { sonuc.Add(kontrol.Ad, kontrol.Calistir()); }
                catch (Exception hata) { sonuc.Add(kontrol.Ad, new Sonuc(Durum.Uyari, "Okunamadı: " + hata.Message)); }
            }
            return sonuc;
        }
    }
}
