"""Replays two separate client sessions against a test-only AgroFleet HTTPS API."""
from base64 import b64encode
from datetime import date
import json
import os
from pathlib import Path
import ssl
import urllib.error
import urllib.request
from uuid import uuid4

base="https://localhost:"+os.environ.get("AGRO_CHECK_PORT","5137")
tls=ssl.create_default_context(cafile=os.environ["AGRO_CHECK_CA"])
def call(path,expected,body=None,token=None):
    hdr={"Content-Type":"application/json"}
    if token: hdr["Authorization"]="Bearer "+token
    req=urllib.request.Request(base+path,data=json.dumps(body).encode() if body is not None else None,headers=hdr)
    try: resp=urllib.request.urlopen(req,context=tls,timeout=10)
    except urllib.error.HTTPError as error: resp=error
    with resp:
        data=resp.read()
        assert resp.status==expected,(path,resp.status,data[:350])
    return json.loads(data) if data else None

def token(user,password,expected=200):
    response=call("/auth/token",expected,{"user":user,"password":password})
    return response["token"] if response else None

def operation(state,kind,row):
    return {"id":str(uuid4()),"expectedRevision":state["revision"],"day":date.today().isoformat(),
        "kind":kind,"body":row}

def patched(state,delta):
    assert state["revision"]==delta["from"]
    for table,changes in delta["tables"].items():
        rows={row["id"]:row for row in state[table]}
        for v in changes:
            if v.get("row") is None: rows.pop(v["id"],None)
            else: rows[v["id"]]=v["row"]
        state[table]=list(rows.values())
    state["revision"]=delta["through"]
    return state

print("PostgreSQL 17, HTTPS, две независимые сессии")
call("/health",200)
call("/fleet",401)
admin=token("qa-admin",os.environ["AGRO_CHECK_ADMIN"])
engineer=token("qa-engineer",os.environ["AGRO_CHECK_ENGINEER"])
operator=token("qa-operator",os.environ["AGRO_CHECK_OPERATOR"])
assert token("qa-admin","invalid",401) is None
a=call("/fleet",200,token=admin)
b=call("/fleet",200,token=engineer)
assert a["revision"]==b["revision"] and len(a["machines"])==len(b["machines"])==40
assert not b["audit"]
call(f"/fleet/changes?after={b['revision']}",403,token=operator)
call(f"/fleet/changes?after={b['revision']}",204,token=engineer)
call(f"/fleet?after={b['revision']}",204,token=admin)
call("/openapi/v1.json",403,token=operator)

doc=Path("artifacts/reports/Примеры_отчётов/01 Реестр сельскохозяйственной техники.pdf").read_bytes()
identifier=str(uuid4())
file={"id":identifier,"machineId":a["machines"][0]["id"],"name":"Проверка "+identifier[:8]+".pdf",
    "mimeType":"application/pdf","added":date.today().isoformat(),"content":b64encode(doc).decode()}
add=operation(a,"attachment.add",file)
call("/sync",403,add,operator)
receipt=call("/sync",200,add,admin)
assert call("/sync",200,add,admin)==receipt
stale=operation(b,"plan.refresh",0)
assert call("/sync",409,stale,engineer)["serverRevision"]==receipt["revision"]
print("Вложение принято один раз, недоступная роль получила 403, устаревшая команда получила 409.")
delta=call(f"/fleet/changes?after={b['revision']}",200,token=engineer)
assert set(delta["tables"])=={"attachments"},delta["tables"].keys()
patched(b,delta)
assert any(x["id"]==identifier and x["name"]==file["name"] for x in b["attachments"])
remove=operation(b,"attachment.remove",identifier)
call("/sync",200,remove,engineer)
patch=call(f"/fleet/changes?after={b['revision']}",200,token=engineer)
assert patch["tables"]["attachments"]==[{"id":identifier,"row":None}]
patched(b,patch)
assert all(x["id"]!=identifier for x in b["attachments"])
assert call("/fleet",200,token=admin)["revision"]==b["revision"]
print("Вторая сессия получила отдельную запись и отметку об удалении. Полный снимок для этих изменений не передавался.")
print("Результат: все проверки пройдены.")
