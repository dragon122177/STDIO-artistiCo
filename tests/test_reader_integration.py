import unittest
from core.resources.reader_selftest import check_reader

class ReaderIntegrationTests(unittest.TestCase):
    def test_real_serialized_texture_bundle(self):
        check_reader()
