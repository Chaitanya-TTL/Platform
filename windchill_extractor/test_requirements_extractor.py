import sys,types,unittest
from types import SimpleNamespace
from unittest.mock import patch
config=types.ModuleType("config");config.HOSTNAME="http://windchill.test";config.USERNAME="user";config.PASSWORD="secret";config.VERIFY_SSL=False;sys.modules["config"]=config
import requirements_extractor as r
class Tests(unittest.TestCase):
 def test_identity(self):self.assertEqual(r.ident("REQ-1 - Material Requirement"),("REQ-1","Material Requirement"))
 def test_invalid_oid(self):
  with self.assertRaises(SystemExit):r.valid("http://bad","OR:wt.doc.WTDocument:")
 def test_ambiguity(self):
  with patch.object(r,"parts",return_value=[{"ID":"1"},{"ID":"2"}]):self.assertEqual(r.extract("part-name","x")["code"],"PART_NAME_AMBIGUOUS")
 def test_categories(self):self.assertEqual(r.category("Maximum Weight Requirement"),"Weight")
 def test_requirements_extractor_preserves_authoritative_resource_uri(self):
  uri="https://windchill.example/Windchill/servlet/odata/v5/ProdMgmt/Parts('OR:wt.part.WTPart:42')"
  part={"ID":"OR:wt.part.WTPart:42","Number":"P-42","@odata.id":uri}
  response=SimpleNamespace(json=lambda:{"value":[]})
  with patch.object(r,"parts",return_value=[part]),patch.object(r,"get",return_value=response):
   result=r.extract("part-oid",part["ID"])
  self.assertEqual(result["part"].get("resourceUri"),uri)
  part_without_uri={key:value for key,value in part.items() if key!="@odata.id"}
  with patch.object(r,"parts",return_value=[part_without_uri]),patch.object(r,"get",return_value=response):
   result=r.extract("part-oid",part_without_uri["ID"])
  self.assertNotIn("resourceUri",result["part"])
if __name__=="__main__":unittest.main()
