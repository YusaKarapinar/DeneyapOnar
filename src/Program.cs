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
            // Kaydırma çubuğu değişince sütunlar yerleşim sonrasında güncellenir.
            liste.ClientSizeChanged += (s, e) =>
            {
                if (!liste.IsHandleCreated || ayarBekliyor) return;
                ayarBekliyor = true;
                liste.BeginInvoke(new Action(() =>
                {
                    ayarBekliyor = false;
                    if (!liste.IsDisposed) GenislikleriAyarla();
                }));
            };
            Shown += async (s, e) =>
            {
                var metin = new StringBuilder();
                var satirlar = await Task.Run(() => Teshis(metin));
                if (IsDisposed) return;
                foreach (var satir in satirlar)
                {
                    var sonuc = satir.Sonuc;
                    var durum = sonuc.Durum == Durum.Uyari ? "Uyarı" : sonuc.Durum.ToString();
                    SatirEkle(satir.Ad, durum, sonuc.Mesaj, sonuc.Durum == Durum.Tamam ? Color.LightGreen
                        : sonuc.Durum == Durum.Hata ? Color.Salmon : Color.Gold);
                    metin.AppendLine($"{satir.Ad} | {durum} | {sonuc.Mesaj}");
                }
                GenislikleriAyarla();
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
                    ForeColor = baslik ? SystemColors.ControlText : Color.Black,
                    Text = metinler[i], AutoSize = true, Dock = DockStyle.Fill,
                    MinimumSize = new Size(0, 38), Margin = Padding.Empty,
                    Padding = new Padding(6), BackColor = renk, UseMnemonic = false,
                    TextAlign = ContentAlignment.MiddleLeft
                }, i, satir);
            }
            if (!baslik)
                liste.Controls.Add(new Button { Text = "Onar", Dock = DockStyle.Fill, Enabled = false }, 3, satir);
        }

        private bool ayarBekliyor;

        private void GenislikleriAyarla()
        {
            if (liste.ClientSize.Width <= 0) return;
            var genislikler = liste.GetColumnWidths();
            liste.SuspendLayout();
            try
            {
                foreach (Control kontrol in liste.Controls)
                {
                    if (!(kontrol is Label)) continue;
                    var sutun = liste.GetColumn(kontrol);
                    if (sutun >= 0 && sutun < genislikler.Length)
                        kontrol.MaximumSize = new Size(Math.Max(1, genislikler[sutun] - 2), 0);
                }
            }
            finally { liste.ResumeLayout(true); }
        }

        private static List<(string Ad, Sonuc Sonuc)> Teshis(StringBuilder log)
        {
            var sonuc = new List<(string, Sonuc)>();
            try
            {
                log.AppendLine($"{DateTime.Now:s} {Environment.MachineName} DeneyapOnar {Application.ProductVersion}");
                var profil = WindowsProfil.Bul(mesaj => log.AppendLine(mesaj));
                log.AppendLine($"Hedef kullanıcı: {profil.Ad} | Profil: {profil.Kok}");
                if (profil.YoneticiyeDonuldu)
                    sonuc.Add(("Profil", new Sonuc(Durum.Uyari,
                        $"Konsol kullanıcısı belirlenemedi. Yönetici profili kullanılıyor: {profil.Ad} • {profil.Kok}")));
                var m = Manifest.Oku();
                var sistem = new WindowsSistem(m, profil);
                var kontroller = new IKontrol[] {
                    new SurucuKontrol(sistem, "CP210x"), new SurucuKontrol(sistem, "CH340"),
                    new PortKontrol(sistem, m), new IdeKontrol(sistem, m.Bul("arduino-ide").version),
                    new PaketKontrol(sistem, m.Bul("deneyap:esp32")), new PaketKontrol(sistem, m.Bul("arduino:avr"))
                };
                foreach (var kontrol in kontroller)
                {
                    try { sonuc.Add((kontrol.Ad, kontrol.Calistir())); }
                    catch (Exception hata) { sonuc.Add((kontrol.Ad, new Sonuc(Durum.Uyari, "Okunamadı: " + hata.Message))); }
                }
            }
            catch (Exception hata)
            {
                sonuc.Add(("Teşhis", new Sonuc(Durum.Hata, "Teşhis tamamlanamadı: " + hata.Message)));
            }
            return sonuc;
        }
    }
}
