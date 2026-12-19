using System;
using System.Collections.Generic;
using System.IO;

namespace DeneyapOnar
{
    public sealed class YedekIslemi
    {
        private readonly List<(string Kaynak, string Hedef)> tasinan = new List<(string, string)>();
        private readonly Profil profil;
        private readonly Action<string> log;
        public YedekIslemi(Profil profil, Action<string> log) { this.profil = profil; this.log = log; }

        private static void Tasi(string kaynak, string hedef)
        {
            Yollar.BaglantiEngelle(kaynak);
            Yollar.BaglantiEngelle(hedef);
            if (Directory.Exists(kaynak)) Directory.Move(kaynak, hedef);
            else File.Move(kaynak, hedef);
        }

        public void Al(string kaynak, string hedef)
        {
            Yollar.Yazilabilir(profil, kaynak);
            log("Yedek " + kaynak + " → " + hedef);
            Tasi(kaynak, hedef);
            tasinan.Add((kaynak, hedef));
        }

        public void Calistir(Action eylem)
        {
            try { eylem(); }
            catch
            {
                for (int i = tasinan.Count - 1; i >= 0; i--)
                {
                    var kayit = tasinan[i];
                    try
                    {
                        Yollar.Yazilabilir(profil, kayit.Kaynak);
                        if (Directory.Exists(kayit.Kaynak) || File.Exists(kayit.Kaynak))
                            Tasi(kayit.Kaynak, kayit.Hedef + ".yarim-" + Guid.NewGuid().ToString("N"));
                        Tasi(kayit.Hedef, kayit.Kaynak);
                        log("Geri yüklendi " + kayit.Kaynak);
                    }
                    catch (Exception hata) { log("Geri yüklenemedi " + kayit.Hedef + " • " + hata.Message); }
                }
                throw;
            }
            finally { tasinan.Clear(); }
        }
    }
}
