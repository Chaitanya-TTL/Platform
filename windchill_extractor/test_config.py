import importlib
import os
import unittest
from unittest.mock import patch

import config


class WindchillConfigTests(unittest.TestCase):
    def test_reads_connection_settings_from_environment(self) -> None:
        settings = {
            "WINDCHILL_HOSTNAME": "windchill.example.test/",
            "WINDCHILL_USERNAME": "test-user",
            "WINDCHILL_PASSWORD": "test-password",
            "WINDCHILL_VERIFY_SSL": "true",
        }

        try:
            with patch.dict(os.environ, settings):
                loaded = importlib.reload(config)
                self.assertEqual(loaded.HOSTNAME, "windchill.example.test")
                self.assertEqual(loaded.WINDCHILL_ORIGIN, "http://windchill.example.test")
                self.assertEqual(loaded.USERNAME, "test-user")
                self.assertEqual(loaded.PASSWORD, "test-password")
                self.assertTrue(loaded.VERIFY_SSL)
        finally:
            importlib.reload(config)

    def test_preserves_configured_http_scheme_and_port(self) -> None:
        try:
            with patch.dict(os.environ, {
                "WINDCHILL_HOSTNAME": '"https://windchill.example.test:8443/"',
                "WINDCHILL_USERNAME": "'quoted-user'",
                "WINDCHILL_PASSWORD": '"quoted-password"',
                "WINDCHILL_VERIFY_SSL": '"false"',
            }):
                loaded = importlib.reload(config)
                self.assertEqual(loaded.WINDCHILL_ORIGIN, "https://windchill.example.test:8443")
                self.assertEqual(loaded.USERNAME, "quoted-user")
                self.assertEqual(loaded.PASSWORD, "quoted-password")
                self.assertFalse(loaded.VERIFY_SSL)
        finally:
            importlib.reload(config)


if __name__ == "__main__":
    unittest.main()
