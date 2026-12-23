import base64
import io
import re
import subprocess
import sys
import unittest
from contextlib import redirect_stderr, redirect_stdout
from pathlib import Path
from unittest.mock import patch

import baglan
import gecmis
import sinif
import toplu
from test_sinif import SAGLAM, pc

GOLDEN = Path(__file__).resolve().parent.parent / "tests/Sozlesme/golden"
TAMAM = "[1/1] CH340\nCH340 | Tamam | Kurulu\n"
KOPTU = ValueError("SSH ile okunamadı. client_loop: send disconnect: Broken pipe")
ULASILAMADI = ValueError("SSH ile okunamadı. ssh: connect to host 192.168.1.9 port 22: Connection timed out")


def yanit(metin, kod=0):
    return f"{kod} {base64.b64encode(metin.encode()).decode()}\r\n"


def golden(ad):
    ilk, metin = (GOLDEN / f"{ad}.txt").read_text(encoding="utf-8").split("\n", 1)
    return int(ilk.removeprefix("Çıkış: ")), metin


class TopluTest(unittest.TestCase):
    def setUp(self):
        self.enterContext(patch.object(baglan, "aglar", return_value=[]))
        self.bul = self.enterContext(patch.object(baglan, "yerelde_bul", return_value=[]))
        self.cagrilar = []

    def calistir(self, yanitlar, komut, girdi="e\n"):
        """yanitlar: bilgisayar -> sırayla verilecek yanıtlar veya hatalar."""
        self.bul.return_value = list(yanitlar)
        kalan = {b: list(y) for b, y in yanitlar.items()}

        def uzakta(b, betik, *_):
            self.cagrilar.append((b, betik))
            sonuc = kalan[b].pop(0)
            if isinstance(sonuc, BaseException):
                raise sonuc
            return sonuc
        with (patch.object(gecmis, "uzakta", uzakta), patch("sys.argv", ["toplu.py", *komut.split()]),
              patch("sys.stdin", io.StringIO(girdi)),
              redirect_stdout(io.StringIO()) as cikti, redirect_stderr(io.StringIO()) as hata):
            try:
                kod = toplu.main()
            except SystemExit as cikis:
                kod = cikis.code
        return kod, cikti.getvalue(), hata.getvalue()

    def calisanlar(self):
        return sorted(b.ip.rsplit(".")[-1] for b, _ in self.cagrilar)

    def test_kismi_basari_ve_yalniz_basarisizda_yeniden_deneme(self):
        kod, cikti, hata = self.calistir({
            pc(12, 7): [yanit(TAMAM)],
            pc(13, 8): [ULASILAMADI, yanit(TAMAM)],
            pc(14, 9): [KOPTU]}, "12-14 onar CH340", "e\ne\n")
        self.assertEqual(self.calisanlar(), ["7", "8", "8", "9"])
        ilk, son = cikti.split("  ✓ 1 başarılı   ✗ 1 başarısız   ? 1 bilinmiyor\n")[1].split("  ✓ 2 başarılı   ? 1 bilinmiyor\n")
        self.assertIn("  ✗ 13   PC-8         -       başarısız\n         └ Bilgisayara ulaşılamadı.", ilk)
        self.assertIn("  ✓ 13   PC-8         -       başarılı", son)
        self.assertIn("  ? 14   PC-9         -       bilinmiyor\n         └ Bağlantı koptu. İş sürüyor veya yarım", son)
        self.assertIn("Önce şunu yazın: toplu 14 teshis", son)
        self.assertIn("Olmayan 1 bilgisayarda yeniden denensin mi?", hata)
        self.assertEqual(kod, 1)

    def test_hepsi_basarili(self):
        kod, cikti, hata = self.calistir({pc(12, 7): [yanit(TAMAM)], pc(None, 8): [yanit(TAMAM)]}, "hepsi onar CH340")
        self.assertEqual((kod, cikti.splitlines()[1]), (0, "  ✓ 2 başarılı"))
        self.assertIn("İşlem: Onarım · CH340\n", hata)
        self.assertIn("2 bilgisayarda başlatılsın mı?", hata)
        self.assertLess(hata.index("PC-7"), hata.index("başlatılsın"))

    def test_kopan_baglanti_basarili_sayilmaz_ve_yeniden_denenmez(self):
        for sonuc in (KOPTU, gecmis.YanitYok("Süre doldu."), "", "0 ***", ValueError("SSH ile okunamadı. ")):
            with self.subTest(sonuc=sonuc):
                kod, cikti, hata = self.calistir({pc(12, 7): [sonuc]}, "12 guncelle")
                self.assertEqual((kod, cikti.splitlines()[1]), (1, "  ? 1 bilinmiyor"))
                self.assertIn("toplu 12 teshis", cikti)
                self.assertNotIn("yeniden denensin", hata)

    def test_onay_verilmezse_baglanilmaz(self):
        for girdi in ("", "\n", "h\n", "evet\n"):
            with self.subTest(girdi=girdi):
                kod, cikti, hata = self.calistir({pc(12, 7): []}, "12 guncelle", girdi)
                self.assertEqual((kod, cikti, self.cagrilar), (1, "", []))
                self.assertIn("hiçbir şey yapılmadı", hata)

    def test_ayni_numara_sorulur(self):
        for komut, girdi, beklenen in (("12 guncelle", "2\ne\n", ["8"]), ("hepsi guncelle", "\ne\n", ["9"]),
                                       ("hepsi guncelle", "1,2\ne\n", ["7", "8", "9"]),
                                       ("12 guncelle", "e\n", []), ("12 guncelle", "3\ne\n", [])):
            with self.subTest(komut=komut, girdi=girdi):
                self.cagrilar.clear()
                self.calistir({b: [yanit("Güncel: 0.15.0\n")] for b in (pc(12, 7), pc(12, 8), pc(13, 9))}, komut, girdi)
                self.assertEqual(self.calisanlar(), beklenen)

    def test_kimligi_baska_numarada_da_olan_sorulur(self):
        bir = pc(12, 7)
        diger = baglan.replace(bir, ip="192.168.1.99", numara=13)
        _, _, hata = self.calistir({bir: [yanit("Güncel: 0.15.0\n")], diger: []}, "12 guncelle", "1\ne\n")
        self.assertIn("numarası veya kimliği aynı", hata)
        self.assertEqual(self.calisanlar(), ["7"])

    def test_ayni_kimlik_iki_kez_calistirilmaz(self):
        bir = pc(12, 7)
        for diger in (baglan.replace(bir, ip="192.168.1.99"), baglan.replace(bir, ip="192.168.1.99", numara=13)):
            with self.subTest(numara=diger.numara):
                kod, _, hata = self.calistir({bir: [], diger: []}, "hepsi guncelle", "1,2\ne\n")
                self.assertEqual((kod, self.cagrilar), (1, []))
                self.assertIn("yalnız birini seçin", hata)

    def test_gecersiz_girdi_kullanim_hatasidir(self):
        for komut in ("0 teshis", "1000 teshis", "15-12 teshis", "12, teshis", "12;calc teshis", "herkes teshis",
                      "12 onar", "12 onar CH340;calc", "12 onar ch340", "12 teshis CH340", "12 guncelle hepsi",
                      "12 sil", "12 onar CH340 --zorla"):
            with self.subTest(komut=komut):
                kod, _, _ = self.calistir({pc(12, 7): []}, komut)
                self.assertEqual((kod, self.cagrilar), (2, []))
        with self.assertRaises(ValueError):
            toplu.calistir(pc(12, 7), "onar", "CH340' ; calc '")

    def test_numara_araligi(self):
        self.assertEqual(toplu.numaralar("12,15, 20-22"), {12, 15, 20, 21, 22})

    def test_bulunamayan_bildirilir(self):
        kod, _, hata = self.calistir({pc(12, 7): [yanit("Güncel: 0.15.0\n")], pc(3, 3): []}, "12-14 guncelle")
        self.assertEqual((kod, self.calisanlar()), (1, ["7"]))
        self.assertIn("Bulunamayan numaralar: 13, 14", hata)
        kod, _, hata = self.calistir({}, "hepsi guncelle")
        self.assertEqual(kod, 1)
        self.assertIn("bilgisayar yok", hata)

    def test_teshis_sinif_ile_aynidir(self):
        kod, cikti, _ = self.calistir({pc(12, 7): [SAGLAM]}, "12 teshis")
        self.assertEqual(kod, 0)
        self.assertIn("✓ 12   PC-7         0.14.1   sağlam", cikti)
        self.assertEqual(self.cagrilar[0][1], sinif.TESHIS)

    def test_uzak_komut_sabittir(self):
        self.calistir({pc(12, 7): [yanit(TAMAM)]}, "12 onar deneyap:esp32")
        self.calistir({pc(12, 7): [yanit("Güncel: 0.15.0\n")]}, "12 guncelle")
        self.assertEqual([re.findall(r"\$exe,'(.*?)'", betik) for _, betik in self.cagrilar],
                         [["--onar deneyap:esp32"], ["--guncelle"]])
        for _, betik in self.cagrilar:
            self.assertNotIn("zorla", betik)
            self.assertNotIn("@", betik.replace("@(", ""))
            # Oturum iş bitmeden kapanmaz, dosya da bırakılmaz.
            for yok in ("Kill", "SURE", "Temp", "Remove-Item"):
                self.assertNotIn(yok, betik)

    def test_bilesenler_uygulamanin_listesidir(self):
        # Listeyi uygulama yazar; sözleşme dosyası değişirse bu test de kırılır.
        self.assertEqual("|".join(toplu.BILESENLER), re.search("--onar <(.*?)>", golden("kullanim")[1])[1])

    def test_onarim_sonucu_sozlesmeden_okunur(self):
        for ad, bilesen, beklenen in (("ch340", "CH340", ("başarılı", "")),
                                      ("kartsiz", "hepsi", ("başarılı", "Kart takılı değil.")),
                                      ("iptal", "hepsi", ("başarısız", "KartOnar şu hatayı verdi: İptal edildi.")),
                                      ("yeniden-baslat", "hepsi", ("yeniden başlatılmalı", "Bilgisayarı yeniden başlatın, sonra teşhisle bakın."))):
            with self.subTest(ad=ad):
                self.assertEqual(toplu.onarim_sonucu(*golden(ad), bilesen), beklenen)

    def test_onarim_hatasi_basarili_sayilmaz(self):
        kart = "port | Hata | " + sinif.KART_YOK
        tam = "\n".join(f"{b} | Tamam | x" for b in toplu.BILESENLER[1:-1]) + "\n" + kart
        for kod, metin, bilesen, durum, ayrinti in (
                (1, "[1/1] IDE\nHata: Süreç kapatma için onay gerekiyor.\narduino-ide | Tamam | x", "arduino-ide",
                 "başarısız", "Açık bir program"),
                (1, "[1/1] CH340\nCH340 | Uyari | Eski", "CH340", "başarısız", "CH340 (uyarı)"),
                (1, "[1/1] CH340\nCH340 | Tamam | x\narduino-ide | Hata | y", "CH340", "başarılı", "Arduino IDE"),
                (1, "arduino-ide | Hata | y", "hepsi", "başarısız", "Arduino IDE"),
                (1, tam.replace("CH340 | Tamam", "CH340 | Uyari"), "hepsi", "başarılı", "CH340 (uyarı)"),
                (1, "Yer yok.\nCH340 | Tamam | x\n" + kart, "CH340", "başarısız", "şunu yazdı: Yer yok."),
                (1, "[1/1] port\n" + kart, "port", "başarısız", "COM portu"),
                (1, TAMAM, "CH340", "başarısız", "beklenen yanıtı vermedi"),
                (0, "", "CH340", "başarısız", "beklenen yanıtı vermedi"),
                (1, tam + "\nKonsol kullanıcısı değişti.", "hepsi", "başarısız", "kullanıcı değişti"),
                (1, "[1/1] CH340\nKonsol kullanıcısı değişti.\nCH340 | Tamam | x\n" + kart, "CH340", "başarısız",
                 "kullanıcı değişti"),
                (1, "[1/1] CH340\nManifest okunamadı; onarım durduruldu.\nTeşhis | Hata | y", "CH340", "başarısız",
                 "kendi dosyasını okuyamadı"),
                (1, "[1/1] CH340\nCH340 | Tamam | x\nTeşhis | Hata | y", "CH340", "başarısız", "kontrol edilemedi"),
                (1, tam + "\nTeşhis | Hata | y", "hepsi", "başarısız", "kontrol edilemedi"),
                (1, "[1/1] CH340\ndisk | Uyari | y", "CH340", "başarısız", "Disk alanı"),
                (1, tam.replace("CP210x", "eksik"), "hepsi", "başarısız", "beklenen yanıtı vermedi")):
            with self.subTest(metin=metin, bilesen=bilesen):
                sonuc = toplu.onarim_sonucu(kod, metin, bilesen)
                self.assertEqual(sonuc[0], durum)
                self.assertIn(ayrinti, sonuc[1])

    def test_kesilme_iletileri_uygulamadakiyle_ayni(self):
        kaynak = Path(__file__).resolve().parent.parent / "src/Core"
        oturum = (kaynak / "Oturum.cs").read_text(encoding="utf-8")
        for ileti in toplu.KESILDI:
            self.assertIn(f'"{ileti}"', oturum)
        self.assertIn(toplu.KAPATMA_ONAYI, (kaynak / "KonsolSonucu.cs").read_text(encoding="utf-8"))

    def test_guncelleme_sonucu(self):
        for kod, metin, durum, surum in ((0, "Güncellendi: 0.14.1 → 0.15.0\n", "başarılı", "0.15.0"),
                                         (0, "Güncel: 0.15.0\n", "başarılı", "0.15.0"),
                                         (1, "Hata: Ağ yok.\n", "başarısız", "-"),
                                         (1, "Güncel: 0.15.0\n", "başarısız", "-"), (0, "", "başarısız", "-")):
            with self.subTest(metin=metin):
                sonuc = toplu.guncelleme_sonucu(kod, metin)
                self.assertEqual((sonuc[0], sonuc[2]), (durum, surum))

    def test_baslamayan_islem_nedenini_soyler(self):
        for sonuc, beklenen in (("YOK", "kurulu değil"), ("SURUYOR", "hâlâ sürüyor."), ("BASLAMADI", "açılamadı"),
                                (ValueError("Host key verification failed."), "Önce şunu yazın: baglan 12"),
                                (FileNotFoundError("ssh"), "ssh programı açılamadı")):
            with self.subTest(sonuc=sonuc):
                _, cikti, _ = self.calistir({pc(12, 7): [sonuc]}, "12 guncelle")
                self.assertIn("✗ 1 başarısız", cikti)
                self.assertIn(beklenen, cikti)

    def test_uzak_metin_temizlenir(self):
        _, cikti, _ = self.calistir({pc(12, 7): [yanit("Hata: \x1b[2Jkötü\u202e\n", 1)]}, "12 guncelle")
        self.assertIn("kötü", cikti)
        self.assertNotRegex(cikti, "[\x1b\u202e]")

    def test_yarida_kesilince_baslayanlar_bilinmiyor(self):
        with patch.object(toplu, "AYNI_ANDA", 1):
            kod, cikti, _ = self.calistir({pc(12, 7): [KeyboardInterrupt()], pc(13, 8): [KOPTU]}, "12,13 guncelle")
        self.assertEqual(kod, 130)
        self.assertIn("bilinmiyor\n         └ Yarıda kestiniz.", cikti)

    def test_baglanti_soru_sormaz_ve_anahtar_denetimini_korur(self):
        asil = subprocess.Popen

        def ac(komut, **k):
            self.komut = komut
            return asil([sys.executable, "-c", f"print({yanit(TAMAM)!r})"], **k)
        with patch("subprocess.Popen", ac):
            self.assertEqual(toplu.calistir(pc(7, 7), "onar", "CH340").durum, "başarılı")
        for secenek in ("BatchMode=yes", f"HostKeyAlias=kartonar-{7:032x}", *baglan.GUVENLI):
            self.assertIn(secenek, self.komut)
        self.assertTrue(self.komut[-1].startswith(baglan.POWERSHELL + " -NoLogo "))
        self.assertNotIn("StrictHostKeyChecking", " ".join(self.komut))


if __name__ == "__main__":
    unittest.main()
