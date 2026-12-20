import io
import json
import shlex
import unittest
from contextlib import redirect_stdout
from pathlib import Path
from unittest.mock import patch

import baglan


class BaglanTest(unittest.TestCase):
    def setUp(self):
        self.get = self.enterContext(patch("urllib.request.urlopen"))
        self.run_ssh = self.enterContext(patch("subprocess.run"))
        self.yanit()

    def yanit(self, adres="https://abc-1.trycloudflare.com", hesap="pc\\ali"):
        paket = {"surum": "tunel-kod", "log": f"TUNEL {adres}\nSSH yok\nKULLANICI {hesap}"}
        self.get.return_value = io.BytesIO(json.dumps(paket).encode())

    @patch("sys.argv", ["baglan.py", "k7m2qx"])
    def test_baglan(self):
        self.run_ssh.return_value.returncode = 23
        self.assertEqual(baglan.main(), 23)
        self.get.assert_called_once()
        istek = self.get.call_args.args[0]
        self.assertEqual(istek.full_url,
                         "https://kartonar-log.nisa5403.workers.dev/log/K7M2QX?format=json")
        self.assertEqual(istek.get_header("User-agent"), "KartOnar-baglan")
        self.assertEqual(self.get.call_args.kwargs, {"timeout": 15})
        self.run_ssh.assert_called_once_with([
            "ssh", "-i", str(Path.home() / ".ssh/deneyap_ed25519"), "-o",
            "ProxyCommand=cloudflared access ssh --hostname abc-1.trycloudflare.com",
            "ali@abc-1.trycloudflare.com"], check=False)

    @patch("sys.argv", ["baglan.py", "K7M2QX", "--yalniz-yazdir"])
    def test_yazdir(self):
        self.yanit(hesap="pc\\Ali Can")
        with redirect_stdout(io.StringIO()) as cikti:
            self.assertEqual(baglan.main(), 0)
        self.assertEqual(shlex.split(cikti.getvalue())[-1], "Ali Can@abc-1.trycloudflare.com")
        self.run_ssh.assert_not_called()

    def test_gecersiz_kod(self):
        with self.assertRaises(ValueError):
            baglan.komut("../log")
        self.get.assert_not_called()

    def test_gecersiz_kayit(self):
        for adres in ("https://api.trycloudflare.com", "https://-a.trycloudflare.com",
                      "https://a-.trycloudflare.com", "https://" + "a" * 64 + ".trycloudflare.com",
                      "http://a.trycloudflare.com", "https://a.trycloudflare.com.evil",
                      "https://a;id.trycloudflare.com", "https://a.trycloudflare.com\nTUNEL b"):
            with self.subTest(adres=adres), self.assertRaises(ValueError):
                self.yanit(adres)
                baglan.komut("K7M2QX")
        with self.assertRaises(ValueError):
            self.yanit(hesap="-oProxyCommand=id")
            baglan.komut("K7M2QX")
        self.run_ssh.assert_not_called()
