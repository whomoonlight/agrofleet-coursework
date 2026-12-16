"""Generate the relational data dictionary from the actual SQLite migration chain."""
from pathlib import Path
import sqlite3

root=Path(__file__).resolve().parents[1]
connection=sqlite3.connect(":memory:")
connection.execute("PRAGMA foreign_keys=ON")
folder=root/"src/AgroFleet.Infrastructure/Migrations"
for path in sorted(folder.glob("*_sqlite.sql")):
    connection.executescript(path.read_text())
connection.execute("CREATE TABLE fleet_schema_migrations(version integer PRIMARY KEY, checksum varchar(64) NOT NULL)")
titles={
    "departments":"Подразделения",
    "employees":"Сотрудники, закреплённые за подразделениями",
    "equipment":"Карточки техники и начальные показания",
    "equipment_attachments":"Вложения паспорта, работ и ремонта",
    "usage_logs":"Смены, наработка, площадь, пробег и топливо",
    "maintenance_rules":"Регламенты обслуживания",
    "maintenance_tasks":"Экземпляры работ, назначения и результаты",
    "maintenance_history":"История действий по работам",
    "repair_orders":"Ремонтные заявки и простои",
    "suppliers":"Поставщики запасных частей",
    "spare_parts":"Справочник склада",
    "stock_transactions":"Приход, списание, инвентаризация и изменение цены",
    "stock_reservations":"Резервы под техническое обслуживание",
    "expenses":"Расходы по машинам",
    "planning_settings":"Параметры прогноза и тариф простоя",
    "audit_log":"Изменения состояния с указанием автора",
    "fleet_checkpoint":"Текущая версия состояния",
    "sync_operations":"Устойчивые идентификаторы операций, очередь и квитанции",
    "fleet_changes":"Недавние пакеты изменённых строк",
    "fleet_schema_migrations":"Версии схемы и контрольные суммы миграций",
}
out=[
    "# Словарь данных AgroFleet","",
    "Таблицы соответствуют миграциям SQLite. Для PostgreSQL типы определены парными SQL-миграциями.",
    "UUID хранятся как TEXT в SQLite и uuid в PostgreSQL. Деньги записываются в целых копейках. "
    "Десятичные показания SQLite хранит как TEXT через EF Core, PostgreSQL как numeric. "
    "Дата соответствует DateOnly, начало и окончание смены вводятся в местном времени.","",
]
for table,purpose in titles.items():
    cols=connection.execute(f'PRAGMA table_info("{table}")').fetchall()
    assert cols,table
    links={column:f"{target}.{target_column}" for _,_,target,column,target_column,*_ in
        connection.execute(f'PRAGMA foreign_key_list("{table}")')}
    unique=set()
    for _,index,is_unique,*_ in connection.execute(f'PRAGMA index_list("{table}")'):
        if is_unique:
            names=[x[2] for x in connection.execute(f'PRAGMA index_info("{index}")')]
            if len(names)==1: unique.add(names[0])
    out.extend([f"## {table}","",purpose,"","| Поле | Тип SQLite | Обязательность, ключи и значение по умолчанию |","| --- | --- | --- |"])
    for _,name,dtype,notnull,default,pk in cols:
        notes=["Обязательно" if notnull or pk else "Может отсутствовать"]
        if pk: notes.append("первичный ключ")
        if name in unique and not pk: notes.append("уникально")
        if name in links: notes.append("внешний ключ на "+links[name])
        if default is not None: notes.append("по умолчанию "+default)
        out.append(f"| {name} | {dtype} | {', '.join(notes)} |")
    out.append("")
out.extend(["## Дополнительные ограничения","",
    "Миграции задают допустимые интервалы длительности, границы параметров прогноза и типы вложений. "
    "Совокупность ссылок работы и ремонта для одного вложения взаимоисключающая. "
    "Проверки пересечений смен, занятости, резерва и допустимых переходов находятся в прикладном слое.",""])
(root/"docs/DATA_DICTIONARY.md").write_text("\n".join(out),encoding="utf-8")
