# Словарь данных AgroFleet

Таблицы соответствуют миграциям SQLite. Для PostgreSQL типы определены парными SQL-миграциями.
UUID хранятся как TEXT в SQLite и uuid в PostgreSQL. Деньги записываются в целых копейках. Десятичные показания SQLite хранит как TEXT через EF Core, PostgreSQL как numeric. Дата соответствует DateOnly, начало и окончание смены вводятся в местном времени.

## departments

Подразделения

| Поле | Тип SQLite | Обязательность, ключи и значение по умолчанию |
| --- | --- | --- |
| Id | TEXT | Обязательно, первичный ключ |
| Name | TEXT | Обязательно |

## employees

Сотрудники, закреплённые за подразделениями

| Поле | Тип SQLite | Обязательность, ключи и значение по умолчанию |
| --- | --- | --- |
| Id | TEXT | Обязательно, первичный ключ |
| Name | TEXT | Обязательно |
| Position | TEXT | Обязательно |
| DepartmentId | TEXT | Обязательно, внешний ключ на departments.Id |
| Phone | TEXT | Обязательно |

## equipment

Карточки техники и начальные показания

| Поле | Тип SQLite | Обязательность, ключи и значение по умолчанию |
| --- | --- | --- |
| Id | TEXT | Обязательно, первичный ключ |
| Inventory | TEXT | Обязательно, уникально |
| Category | TEXT | Обязательно |
| Manufacturer | TEXT | Обязательно |
| Model | TEXT | Обязательно |
| Year | INTEGER | Обязательно |
| InitialHours | TEXT | Обязательно |
| InitialKm | TEXT | Обязательно |
| Commissioned | TEXT | Обязательно |
| Status | INTEGER | Обязательно |
| DepartmentId | TEXT | Может отсутствовать, внешний ключ на departments.Id |
| EmployeeId | TEXT | Может отсутствовать, внешний ключ на employees.Id |
| Serial | TEXT | Обязательно |
| Registration | TEXT | Обязательно |
| Location | TEXT | Обязательно |
| Notes | TEXT | Обязательно |
| Purchased | TEXT | Может отсутствовать |
| PurchasePrice | INTEGER | Обязательно |
| Specifications | TEXT | Обязательно, по умолчанию '' |

## equipment_attachments

Вложения паспорта, работ и ремонта

| Поле | Тип SQLite | Обязательность, ключи и значение по умолчанию |
| --- | --- | --- |
| Id | TEXT | Обязательно, первичный ключ |
| MachineId | TEXT | Обязательно, внешний ключ на equipment.Id |
| WorkId | TEXT | Может отсутствовать, внешний ключ на maintenance_tasks.Id |
| RepairId | TEXT | Может отсутствовать, внешний ключ на repair_orders.Id |
| Name | TEXT | Обязательно |
| MimeType | TEXT | Обязательно |
| Added | TEXT | Обязательно |
| Content | BLOB | Обязательно |

## usage_logs

Смены, наработка, площадь, пробег и топливо

| Поле | Тип SQLite | Обязательность, ключи и значение по умолчанию |
| --- | --- | --- |
| Id | TEXT | Обязательно, первичный ключ |
| MachineId | TEXT | Обязательно, внешний ключ на equipment.Id |
| EmployeeId | TEXT | Обязательно, внешний ключ на employees.Id |
| Start | TEXT | Обязательно |
| End | TEXT | Обязательно |
| StartHours | TEXT | Обязательно |
| EndHours | TEXT | Обязательно |
| Kilometers | TEXT | Обязательно |
| Area | TEXT | Обязательно |
| FuelLiters | TEXT | Обязательно |
| Operation | TEXT | Обязательно |

## maintenance_rules

Регламенты обслуживания

| Поле | Тип SQLite | Обязательность, ключи и значение по умолчанию |
| --- | --- | --- |
| Id | TEXT | Обязательно, первичный ключ |
| Name | TEXT | Обязательно |
| Category | TEXT | Обязательно |
| Model | TEXT | Обязательно |
| Hours | TEXT | Может отсутствовать |
| Kilometers | TEXT | Может отсутствовать |
| Days | INTEGER | Может отсутствовать |
| SeasonMonth | INTEGER | Может отсутствовать |
| SeasonDay | INTEGER | Может отсутствовать |
| Checklist | TEXT | Обязательно |
| PlannedCost | INTEGER | Обязательно |
| Source | TEXT | Обязательно |
| EstimatedMinutes | INTEGER | Обязательно, по умолчанию 60 |

## maintenance_tasks

Экземпляры работ, назначения и результаты

| Поле | Тип SQLite | Обязательность, ключи и значение по умолчанию |
| --- | --- | --- |
| Id | TEXT | Обязательно, первичный ключ |
| MachineId | TEXT | Обязательно, внешний ключ на equipment.Id |
| RuleId | TEXT | Может отсутствовать, внешний ключ на maintenance_rules.Id |
| EmployeeId | TEXT | Может отсутствовать, внешний ключ на employees.Id |
| Title | TEXT | Обязательно |
| Status | INTEGER | Обязательно |
| Assigned | TEXT | Может отсутствовать |
| Completed | TEXT | Может отсутствовать |
| CompletionHours | TEXT | Может отсутствовать |
| CompletionKm | TEXT | Может отсутствовать |
| Cost | INTEGER | Обязательно |
| Notes | TEXT | Обязательно |
| StartMinute | INTEGER | Может отсутствовать |
| PlannedMinutes | INTEGER | Обязательно, по умолчанию 60 |
| ActualMinutes | INTEGER | Может отсутствовать |
| ChecklistSnapshot | TEXT | Может отсутствовать |
| ChecklistEvidence | TEXT | Обязательно, по умолчанию '' |
| PlannedCost | INTEGER | Может отсутствовать |

## maintenance_history

История действий по работам

| Поле | Тип SQLite | Обязательность, ключи и значение по умолчанию |
| --- | --- | --- |
| Id | TEXT | Обязательно, первичный ключ |
| WorkId | TEXT | Обязательно, внешний ключ на maintenance_tasks.Id |
| Date | TEXT | Обязательно |
| Action | TEXT | Обязательно |
| Reason | TEXT | Обязательно |

## repair_orders

Ремонтные заявки и простои

| Поле | Тип SQLite | Обязательность, ключи и значение по умолчанию |
| --- | --- | --- |
| Id | TEXT | Обязательно, первичный ключ |
| MachineId | TEXT | Обязательно, внешний ключ на equipment.Id |
| EmployeeId | TEXT | Может отсутствовать, внешний ключ на employees.Id |
| Description | TEXT | Обязательно |
| Opened | TEXT | Обязательно |
| Closed | TEXT | Может отсутствовать |
| Status | INTEGER | Обязательно |
| Cost | INTEGER | Обязательно |
| Severity | INTEGER | Обязательно, по умолчанию 1 |
| ReportedBy | TEXT | Может отсутствовать, внешний ключ на employees.Id |
| Started | TEXT | Может отсутствовать |
| Cause | TEXT | Обязательно, по умолчанию '' |
| Result | TEXT | Обязательно, по умолчанию '' |
| DowntimeHours | TEXT | Может отсутствовать |
| SuspectedCause | TEXT | Обязательно, по умолчанию '' |

## suppliers

Поставщики запасных частей

| Поле | Тип SQLite | Обязательность, ключи и значение по умолчанию |
| --- | --- | --- |
| Id | TEXT | Обязательно, первичный ключ |
| Name | TEXT | Обязательно |
| Contact | TEXT | Обязательно |

## spare_parts

Справочник склада

| Поле | Тип SQLite | Обязательность, ключи и значение по умолчанию |
| --- | --- | --- |
| Id | TEXT | Обязательно, первичный ключ |
| Code | TEXT | Обязательно, уникально |
| Name | TEXT | Обязательно |
| Unit | TEXT | Обязательно |
| Opening | INTEGER | Обязательно |
| Minimum | INTEGER | Обязательно |
| UnitPrice | INTEGER | Обязательно |
| SupplierId | TEXT | Может отсутствовать, внешний ключ на suppliers.Id |
| Category | TEXT | Обязательно, по умолчанию '' |
| Location | TEXT | Обязательно, по умолчанию '' |
| CompatibleModels | TEXT | Обязательно, по умолчанию '' |

## stock_transactions

Приход, списание, инвентаризация и изменение цены

| Поле | Тип SQLite | Обязательность, ключи и значение по умолчанию |
| --- | --- | --- |
| Id | TEXT | Обязательно, первичный ключ |
| PartId | TEXT | Обязательно, внешний ключ на spare_parts.Id |
| Delta | INTEGER | Обязательно |
| Kind | TEXT | Обязательно |
| WorkId | TEXT | Может отсутствовать, внешний ключ на maintenance_tasks.Id |
| RepairId | TEXT | Может отсутствовать, внешний ключ на repair_orders.Id |
| Cost | INTEGER | Обязательно |
| Day | TEXT | Обязательно |

## stock_reservations

Резервы под техническое обслуживание

| Поле | Тип SQLite | Обязательность, ключи и значение по умолчанию |
| --- | --- | --- |
| Id | TEXT | Обязательно, первичный ключ |
| PartId | TEXT | Обязательно, внешний ключ на spare_parts.Id |
| Quantity | INTEGER | Обязательно |
| WorkId | TEXT | Обязательно, внешний ключ на maintenance_tasks.Id |
| Released | INTEGER | Обязательно |

## expenses

Расходы по машинам

| Поле | Тип SQLite | Обязательность, ключи и значение по умолчанию |
| --- | --- | --- |
| Id | TEXT | Обязательно, первичный ключ |
| MachineId | TEXT | Обязательно, внешний ключ на equipment.Id |
| Day | TEXT | Обязательно |
| Category | TEXT | Обязательно |
| Amount | INTEGER | Обязательно |
| FuelLiters | TEXT | Обязательно |

## planning_settings

Параметры прогноза и тариф простоя

| Поле | Тип SQLite | Обязательность, ключи и значение по умолчанию |
| --- | --- | --- |
| Id | TEXT | Обязательно, первичный ключ |
| AveragingDays | INTEGER | Обязательно |
| WarningDays | INTEGER | Обязательно |
| WarningPercent | INTEGER | Обязательно |
| DowntimeKopecksPerHour | INTEGER | Обязательно |

## audit_log

Изменения состояния с указанием автора

| Поле | Тип SQLite | Обязательность, ключи и значение по умолчанию |
| --- | --- | --- |
| Id | TEXT | Обязательно, первичный ключ |
| Time | TEXT | Обязательно |
| Actor | TEXT | Обязательно |
| Command | TEXT | Обязательно |

## fleet_checkpoint

Текущая версия состояния

| Поле | Тип SQLite | Обязательность, ключи и значение по умолчанию |
| --- | --- | --- |
| Id | INTEGER | Обязательно, первичный ключ |
| Version | INTEGER | Обязательно |

## sync_operations

Устойчивые идентификаторы операций, очередь и квитанции

| Поле | Тип SQLite | Обязательность, ключи и значение по умолчанию |
| --- | --- | --- |
| Id | TEXT | Обязательно, первичный ключ |
| Version | INTEGER | Обязательно |
| Body | TEXT | Обязательно |
| Actor | TEXT | Обязательно |
| Pending | INTEGER | Обязательно |

## fleet_changes

Недавние пакеты изменённых строк

| Поле | Тип SQLite | Обязательность, ключи и значение по умолчанию |
| --- | --- | --- |
| Version | INTEGER | Обязательно, первичный ключ |
| Body | TEXT | Обязательно |

## fleet_schema_migrations

Версии схемы и контрольные суммы миграций

| Поле | Тип SQLite | Обязательность, ключи и значение по умолчанию |
| --- | --- | --- |
| version | INTEGER | Обязательно, первичный ключ |
| checksum | varchar(64) | Обязательно |

## Дополнительные ограничения

Миграции задают допустимые интервалы длительности, границы параметров прогноза и типы вложений. Совокупность ссылок работы и ремонта для одного вложения взаимоисключающая. Проверки пересечений смен, занятости, резерва и допустимых переходов находятся в прикладном слое.
