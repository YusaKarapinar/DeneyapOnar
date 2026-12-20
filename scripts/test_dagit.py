import hashlib
import http.client
import threading
import unittest
from http.server import ThreadingHTTPServer
from unittest.mock import Mock, patch

import dagit


class DagitimTest(unittest.TestCase):
    def setUp(self):
        self.http = ThreadingHTTPServer(("127.0.0.1", 0), dagit.Istek)
        self.http.dosyalar = {"/msi": b"msi", "/tunel": b"exe"}
        threading.Thread(target=self.http.serve_forever, args=(0.01,), daemon=True).start()
        self.addCleanup(self.http.server_close)
        self.addCleanup(self.http.shutdown)

    def test_pilot(self):
        self.assertEqual([yol for yol, _, _ in dagit.paketler()], ["/msi", "/tunel"])

    def test_yalniz_iki_yol(self):
        for yol in ("/", "/../msi", "/%2e%2e/tunel", "/msi?x", "/msi", "/tunel"):
            bag = http.client.HTTPConnection(*self.http.server_address, timeout=2)
            self.addCleanup(bag.close)
            bag.request("GET", yol)
            yanit = bag.getresponse()
            if yol in self.http.dosyalar:
                self.assertEqual(yanit.status, 200)
                self.assertEqual(yanit.read(), self.http.dosyalar[yol])
            else:
                self.assertEqual(yanit.status, 404)

    def test_indirme_ozeti(self):
        url = f"http://127.0.0.1:{self.http.server_port}/msi"
        with patch.dict("os.environ", {"no_proxy": "127.0.0.1"}):
            self.assertEqual(dagit.indir(url, hashlib.sha256(b"msi").hexdigest()), b"msi")
            with self.assertRaises(ValueError):
                dagit.indir(url, "0" * 64)

    def test_kesif(self):
        udp = Mock()
        adres = ("192.168.1.2", 57000)
        udp.recvfrom.side_effect = [(b"KartOnar/1?", ("8.8.8.8", 4567)),
                                    (b"KartOnar/1?x", adres), (b"KartOnar/1?", adres)]
        with self.assertRaises(StopIteration):
            dagit.kesif(udp)
        udp.sendto.assert_called_once_with(b"KartOnar/1!", adres)
