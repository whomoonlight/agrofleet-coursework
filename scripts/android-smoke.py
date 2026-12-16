"""Run an offline Android check against a dedicated test emulator."""
import argparse
import re
import subprocess as sp
import time
import xml.etree.ElementTree as ET
from pathlib import Path

parser=argparse.ArgumentParser()
parser.add_argument("serial")
parser.add_argument("--adb",default="adb")
args=parser.parse_args()
adb=[args.adb,"-s",args.serial]
app="ru.agrofleet.coursework"
root=Path(__file__).resolve().parents[1]
screens=root/"artifacts/documentation/screenshots"

def call(*args):
    return sp.check_output(adb+list(args))

def shell(*args):
    return call("shell",*args).decode().strip()

def ui():
    shell("uiautomator","dump","/sdcard/agro-check.xml")
    return list(ET.fromstring(call("exec-out","cat","/sdcard/agro-check.xml")).iter("node"))

def click(node):
    a,b,c,d=map(int,re.findall(r"\d+",node.get("bounds")))
    shell("input","tap",str((a+c)//2),str((b+d)//2))
    time.sleep(0.65)

def has(nodes,text):
    return [n for n in nodes if n.get("text")==text or n.get("content-desc")==text]

def find(nodes,text):
    hits=has(nodes,text)
    assert hits,(text,[n.get("text") for n in nodes if n.get("text")])
    return hits[-1]

def shot(name):
    (screens/name).write_bytes(call("exec-out","screencap","-p"))

def launch():
    shell("am","force-stop",app)
    activity=shell("cmd","package","resolve-activity","--brief",app).splitlines()[-1]
    result=shell("am","start","-W","-n",activity)
    assert "Status: ok" in result,result
    time.sleep(3)
    return ui()

def entry(nodes, text=""):
    return [n for n in nodes if n.get("class")=="android.widget.EditText" and n.get("text")==text][0]

def choose_report(menu):
    for _ in range(7):
        nodes=ui()
        if has(nodes,menu):
            button=has(nodes,menu)[0]
            a,b,c,d=map(int,re.findall(r"\d+",button.get("bounds")))
            opens=[n for n in has(nodes,"Открыть") if abs(int(re.findall(r"\d+",n.get("bounds"))[1])-b)<170]
            if opens:
                click(min(opens,key=lambda n:abs(int(re.findall(r"\d+",n.get("bounds"))[1])-b)))
                return
        shell("input","swipe","410","1320","410","430","600")
        time.sleep(0.5)
    raise AssertionError(f"В меню не найден раздел {menu}")

print("Android",shell("getprop","ro.build.version.release"),shell("getprop","ro.product.cpu.abi"),flush=True)
shell("svc","wifi","disable")
shell("svc","data","disable")
nodes=launch()
find(nodes,"40")
find(nodes,"90%")
shot("01-dashboard-android.png")
print("Офлайн запуск: 40 машин, 90% готовности.",flush=True)
click(find(nodes,"Техника"))
nodes=ui()
find(nodes,"Показано записей: 40")
shot("02-fleet-android.png")
click(has(nodes,"Открыть")[1])
click(find(ui(),"Паспорт"))
nodes=ui()
assert any("Кировец К-742" in (n.get("text") or "") for n in nodes)
shot("04-passport-android.png")
click(find(nodes,"Закрыть"))
print("Реестр и паспорт АФ-002 открылись.",flush=True)
click(find(ui(),"ТО"))
nodes=ui()
shot("03-plan-android.png")
click(find(nodes,"Добавить"))
nodes=ui()
title="QA-AgroFleet-"+str(int(time.time()))[-6:]
click(entry(nodes))
shell("input","text",title)
time.sleep(0.5)
nodes=ui()
assert has(nodes,title),[(n.get("text"),n.get("class")) for n in nodes if n.get("text")]
shell("input","keyevent","4")
nodes=ui()
click(find(nodes,"Сохранить"))
nodes=ui()
find(nodes,"План ТО")
print("Ручная работа создана в офлайн-режиме.",flush=True)
nodes=launch()
click(find(nodes,"ТО"))
nodes=ui()
click(entry(nodes,"Поиск по списку"))
shell("input","text",title)
time.sleep(1)
shell("input","keyevent","4")
nodes=ui()
find(nodes,title)
shot("05-plan-saved-android.png")
print("Поиск по названию после холодного перезапуска нашёл сохранённую работу.",flush=True)

click(find(nodes,"Разделы"))
choose_report("Отчёты")
nodes=ui()
click(find(nodes,"Реестр сельскохозяйственной техники"))
click(find(ui(),"Продолжить"))
click(find(ui(),"Сформировать"))
click(find(ui(),"PDF"))
time.sleep(3)
name=next(s for s in shell("run-as",app,"ls","cache").splitlines() if s.endswith("-01.pdf"))
raw=call("exec-out","run-as",app,"cat","cache/"+name)
assert raw.startswith(b"%PDF-") and len(raw)>1000
reports=root/"artifacts/reports/Примеры_отчётов"
reports.mkdir(parents=True,exist_ok=True)
(reports/"01 Реестр сельскохозяйственной техники.pdf").write_bytes(raw)
print("PDF реестра сформирован в Android и извлечён из кэша приложения.",flush=True)
print("Результат: все перечисленные проверки пройдены.",flush=True)
