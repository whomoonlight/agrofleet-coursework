import fs from "node:fs/promises";
import path from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";

const root = path.dirname(path.dirname(fileURLToPath(import.meta.url)));
const modules = process.env.AGRO_NODE_MODULES;
const skill = process.env.AGRO_SLIDES_SKILL;
if (!modules || !skill) throw new Error("Set AGRO_NODE_MODULES and AGRO_SLIDES_SKILL");
const { Presentation, PresentationFile } = await import(pathToFileURL(
  path.join(modules, "@oai/artifact-tool/dist/artifact_tool.mjs")
).href);
const font = "Arial";
const navy = "#142F24", green = "#296047", muted = "#4D6055", paper = "#F3F6F0";
const deck = Presentation.create({slideSize:{width:1280,height:720}});
const dir = path.join(root, ".presentation-qa");
const finalPath = path.join(root, "artifacts/defense/Защита_AgroFleet.pptx");

function box(slide, name, text, left, top, width, height, size, color = navy, bold = false) {
  const shape = slide.shapes.add({name,geometry:"textbox",position:{left,top,width,height},
    fill:"none",line:{style:"solid",fill:"none",width:0}});
  shape.text = text;
  shape.text.style = {fontFamily:font,fontSize:size+"pt",color,bold,
    insets:{left:0,right:0,top:0,bottom:0},verticalAlignment:"top"};
  return shape;
}

function heading(title, sub) {
  const slide = deck.slides.add();
  slide.background.fill = paper;
  box(slide,"Title",title,66,56,1150,62,32,navy,true);
  box(slide,"Subtitle",sub,67,137,1110,60,17,muted);
  return slide;
}

function column(slide, items, left, width, top=223, gap=127) {
  items.forEach(([label, detail], i) => {
    box(slide,"Panel heading",label,left,top+i*gap,width,42,21,green,true);
    box(slide,"Explanation",detail,left,top+i*gap+47,width,75,17);
  });
}

async function image(slide,name,pos,alt) {
  const bytes = await fs.readFile(path.join(root,"artifacts",name));
  slide.images.add({blob:bytes.buffer.slice(bytes.byteOffset,bytes.byteOffset+bytes.byteLength),
    contentType:"image/png",alt,fit:"contain",position:pos});
}

async function diagram(slide, name, alt) {
  await image(slide,"diagrams/"+name+".png",{left:75,top:210,width:1130,height:460},alt);
}

const cover=deck.slides.add();
cover.background.fill=navy;
box(cover,"Institution","РГАУ-МСХА имени К. А. Тимирязева",70,73,1110,38,19,"#DBE8DE");
box(cover,"Product name","AgroFleet",70,166,1100,62,31,"#C8E895",true);
box(cover,"Title","Учёт сельскохозяйственной техники\nи планирование обслуживания",70,244,1120,192,42,"#FFFFFF",true);
box(cover,"Author","Красовский Богдан Александрович\nДЭ 21-25, Москва, 2026",72,553,1100,90,19,"#DBE8DE");
cover.speakerNotes.text="Представить тему и сразу назвать практический результат: нативный клиент и сервер учёта техники.";

const s2=heading("Зачем связывать смены и обслуживание","Наработка меняется с сезонной загрузкой парка");
column(s2,[
  ["Разрозненные данные","Паспорт, журнал смен и остатки деталей ведутся в отдельных записях."],
  ["Пропущенные сроки","Порог по моточасам может наступить раньше календарной даты."],
  ["Работа в поле","Наработку можно сохранить на устройстве при отсутствии сети."]
],67,1060);
s2.speakerNotes.text="Пояснить, почему инженер смотрит и на показания двигателя, и на дату.";

const s3=heading("Цель и задачи","Разработать приложение для учёта парка и планирования ТО");
column(s3,[["Предметная модель","Связать технику, смены, работы, неисправности и склад."],
  ["Расчёт регламентов","Проверять моточасы, километры, календарные интервалы и сезонные даты."],
  ["Проверка","Испытать расчёт, локальное хранение и API. Запустить сборку Android."]],67,1080);

const s4=heading("Процесс технического обслуживания","Работа проходит от регистрации смены до нового цикла");
column(s4,[["Оператор","Вводит длительность смены, показания и расход топлива."],
  ["Инженер","Уточняет регламент и назначает выполнение."],
  ["Механик","Завершает работу и отражает использованные материалы."]],67,1090);

const s5=heading("Подходы к планированию","Источники наработки и учёт истории отличаются");
column(s5,[["John Deere Operations Center","Телеметрия подключённой техники и планирование сервиса."],
  ["Fleetio","Напоминания, заказ-наряды и оценка соблюдения сроков."],
  ["AgroFleet","Ручной журнал смен, локальные данные и расчёт по регламентам."]],67,1100);
s5.speakerNotes.text="Источники: https://salesmanual.deere.com/customer/sales/salesmanual/en_NA/commercial_mowers/attachments/_jdlink_connectivity_attachments.html\nhttps://help.fleetio.com/en_US/maintenance/preventative-maintenance-compliance-overview";

const s6=heading("Рабочие разделы AgroFleet","Учебная база готова к первому запуску без подключения");
column(s6,[["Парк","Техника, паспорт с QR и документами, сотрудники и смены."],
  ["Сервис","Календарь, чек-лист ТО, этапы ремонта и склад."],
  ["Отчёты и данные","12 выборок в XLSX и PDF, график расходов, CSV и копия учебной базы."]],67,1090);

const s7=heading("Технологии проекта","Общие бизнес-правила используются клиентом и API");
column(s7,[["Клиент","C#, .NET MAUI, XAML и MVVM."],["Локальное хранилище","SQLite и Entity Framework Core."]],67,500);
column(s7,[["Сервер","ASP.NET Core Web API, JSON и PostgreSQL."],["Обмен","HTTPS, JWT и журнал изменений по версиям."]],660,515);
s7.speakerNotes.text="Документация MVVM: https://learn.microsoft.com/en-us/dotnet/maui/xaml/fundamentals/mvvm";

const s8=heading("Архитектура компонентов","Интерфейс использует доменные правила через прикладной слой");
await diagram(s8,"Architecture/02-components","Компоненты клиентского приложения и сервера");

const s9=heading("Реляционная модель","Машина связана с журналом смен, работами и неисправностями");
await diagram(s9,"ER/05-relationships","Связи таблиц и внешние ключи");

const s10=heading("Алгоритм расчёта срока ТО","Расчёт использует лимиты и фактическую историю");
column(s10,[["Порог 1450 мч","Прошлое ТО при 1200 мч, интервал 250 мч."],
  ["Остаток 15 мч","Текущее показание 1435 мч."],
  ["Прогноз 5 дней","Средняя наработка 3 мч в день."]],67,510);
column(s10,[["Срочность","Равенство порогу даёт наступивший срок, превышение даёт просрочку."],
  ["Отдельное назначение","Перенос работы сохраняет изменение расписания и причину."]],655,520);
s10.speakerNotes.text="При любом более раннем календарном или сезонном сроке берётся этот срок. Пять дней в примере имеют смысл при отсутствии более ранней границы.";

const s11=heading("Целевая платформа macOS","В проекте предусмотрена нативная цель Mac Catalyst");
column(s11,[["Общий интерфейс","Те же страницы, модели представления и SQLite."],
  ["Окружение для сборки","Установлен Xcode. Первичная настройка и проверка сборки Mac Catalyst ещё требуются."],
  ["Проверенный запуск","Демонстрация выполнена на Android-эмуляторе."]],67,1100);
s11.speakerNotes.text="Источник требования Xcode: https://learn.microsoft.com/en-us/dotnet/maui/mac-catalyst/cli";

const s12=heading("Интерфейс Android","Экраны установленного AgroFleet в учебном режиме");
for (const [file,x,caption] of [
  ["01-dashboard-android.png",230,"Обзор"],
  ["02-fleet-android.png",529,"Техника"],
  ["03-plan-android.png",828,"План ТО"],
]) {
  const pos={left:x,top:200,width:225,height:400};
  await image(s12,"documentation/screenshots/"+file,pos,caption);
  box(s12,"Screenshot caption",caption,x,617,225,42,17,green,true);
}
s12.speakerNotes.text="Источник: Android 11 ARM64, запущенная сборка, синтетические данные.";

const s13=heading("Синхронизация изменений","UUID помогает отличить повтор запроса от новой команды");
await diagram(s13,"UML/09-sync","Сохранение очереди, версионирование и конфликты");

const s14=heading("Результаты испытаний","Проверены расчёт, данные, сетевой обмен и запуск клиента");
column(s14,[["19 автотестов","15 модульных и 4 интеграционных теста SQLite."],
  ["PostgreSQL 17.12","HTTPS, пять миграций, роли, конфликт 409 и обмен изменениями."],
  ["Android 11 ARM64","Подписанный APK установлен и запущен с отключённой сетью."]],67,1130);
s14.speakerNotes.text="Протоколы находятся в artifacts/reports. Проверки PostgreSQL и нативного запуска проводились отдельно.";

const s15=heading("Итоги работы","Расчёт ТО связан с фактической эксплуатацией машины");
column(s15,[["Готово к демонстрации","Учебный парк, история смен, план, ремонт, склад и отчёты."],
  ["Основной результат","Наработка обновляет сроки, а завершение открывает следующий цикл."],
  ["Продолжение проекта","Проверка Mac Catalyst и испытания на физических устройствах."]],67,1090);
s15.speakerNotes.text="Закончить на практическом результате и ответить на вопросы по ограничениям.";

await fs.mkdir(dir,{recursive:true});
const candidatePath = path.join(dir,"candidate.pptx");
await (await PresentationFile.exportPptx(deck)).save(candidatePath);
const { finalizePresentation } = await import(pathToFileURL(
  path.join(skill,"container_tools/artifact_tool_utils.mjs")
).href);
const report = await finalizePresentation({
  explicitTotalSlideCount:15, workspaceDir:root, candidatePath, finalPath,
  pythonExecutable:process.env.AGRO_PYTHON,
  integrityValidatorPath:path.join(skill,"container_tools/inspect_presentation_package_integrity.py"),
  layoutValidatorPath:path.join(skill,"container_tools/inspect_presentation_layout_geometry.py"),
  layoutArgs:["--expected-slide-size-emu","12192000,6858000","--validate-bullet-geometry"],
  fontPolicy:{basis:"design",families:[font]},verifyArtifactToolImport:true,
  receiptPath:path.join(dir,"defense.validation.json"),
});
console.log(JSON.stringify({finalPath,result:report.status??"validated"}));

for (const [i,slide] of deck.slides.items.entries()) {
  const blob=await deck.export({slide,format:"png",scale:1});
  await fs.writeFile(path.join(dir,"slide-"+String(i+1).padStart(2,"0")+".png"),new Uint8Array(await blob.arrayBuffer()));
}
