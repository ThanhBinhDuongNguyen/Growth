import json,copy
from pathlib import Path
from jsonschema import Draft202012Validator,FormatChecker
root=Path(__file__).parent
results=[]
for path in sorted(root.glob('*.request.schema.json')):
 hid=path.name[:3];schema=json.loads(path.read_text());Draft202012Validator.check_schema(schema)
 v=Draft202012Validator(schema,format_checker=FormatChecker())
 good=json.loads((root/'fixtures'/f'{hid}.valid.json').read_text())
 cases=[('valid',good,True),('missing-key',json.loads((root/'fixtures'/f'{hid}.invalid.json').read_text()),False)]
 for key,value in [('schemaVersion',999),('contractId','H99')]:
  bad=copy.deepcopy(good);bad[key]=value;cases.append((key,bad,False))
 bad=copy.deepcopy(good);bad['data']['unexpectedField']=True;cases.append(('unknown-field',bad,False))
 bad=copy.deepcopy(good);bad['occurredAt']='not-a-time';cases.append(('timestamp',bad,False))
 for label,data,expected in cases:
  errors=list(v.iter_errors(data));ok=(not errors)==expected
  results.append({'gate':hid,'case':label,'pass':ok})
  if not ok:raise AssertionError((hid,label,[e.message for e in errors]))
 response=json.loads((root/f'{hid}.response.schema.json').read_text());Draft202012Validator.check_schema(response)
 Draft202012Validator(response,format_checker=FormatChecker()).validate(json.loads((root/'fixtures'/f'{hid}.response.valid.json').read_text()))
 results.append({'gate':hid,'case':'response-valid','pass':True})
(root/'validation-results.json').write_text(json.dumps({'scope':'Schema fixtures only; no live API, concurrency, RBAC or business service tested','tests':results},indent=2))
print(f'{len(results)} schema checks passed. Domain/UAT services not executed.')
