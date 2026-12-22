"""Generate editable, self-contained SVG diagrams from the AgroFleet design."""
from html import escape
from pathlib import Path

OUT = Path(__file__).resolve().parents[1] / "artifacts" / "diagrams"
VIEWS = [
    ("UML/01-variants", "Роли и варианты использования", [
        ("Оператор", "Смена и наработка", "Заявка о неисправности"),
        ("Механик", "Назначенные работы", "Выполнение ТО"),
        ("Инженер", "Техника и регламенты", "План и склад"),
        ("Администратор", "Сотрудники и справочники", "Журнал операций"),
    ]),
    ("Architecture/02-components", "Компоненты приложения", [
        ("Страницы XAML", "Модели представления", "FleetClient"),
        ("FleetClient", "FleetOperations", "MaintenancePlanningService"),
        ("FleetClient", "FleetStore и EF Core", "SQLite"),
        ("FleetClient", "ASP.NET Core API", "EF Core и PostgreSQL"),
    ]),
    ("UML/03-classes", "Классы и зависимости", [
        ("Workspace", "FleetClient", "IFleetStore"),
        ("FleetStore", "FleetDb", "Таблицы и транзакция"),
        ("FleetOperations", "Fleet", "Machine, Usage, Work"),
        ("FleetOperations", "MaintenancePlanningService", "Plan"),
    ]),
    ("Architecture/04-deployment", "Размещение компонентов", [
        ("Устройство", "MAUI + SQLite", "Локальный пользователь"),
        ("Клиент с доступом", "HTTPS и токен JWT", "ASP.NET Core"),
        ("Процесс API", "Npgsql и EF Core", "PostgreSQL"),
    ]),
    ("ER/05-relationships", "Связи таблиц и внешние ключи", [
        ("Подразделение", "1 → N   Сотрудник", "1 → N   Техника"),
        ("Техника", "1 → N   Эксплуатация", "Машина + сотрудник"),
        ("Техника и регламент", "1 → N   Работа ТО", "1 → N   История работы"),
        ("Техника", "1 → N   Ремонт", "Исполнитель"),
        ("Запчасть", "1 → N   Движение", "Работа ТО или ремонт"),
        ("Запчасть", "1 → N   Резерв", "Работа ТО"),
        ("Техника", "1 → N   Расход", "Дата и сумма"),
        ("Машина, работа или ремонт", "1 → N   Вложение", "Тип, дата и содержимое"),
    ]),
    ("Algorithms/06-planning", "Расчёт следующего технического обслуживания", [
        ("Наработка и регламент", "Выбрать базовые значения", "Последнее ТО / ввод"),
        ("Часы, км, календарь", "Рассчитать пороги", "Независимые остатки"),
        ("Есть история смен?", "Оценить средний темп", "Спрогнозировать даты"),
        ("Пороги достигнуты?", "Определить срочность", "Создать открытый цикл"),
        ("ТО выполнено", "Сохранить показания", "Пересчитать следующий цикл"),
    ]),
    ("UML/07-usage", "Последовательность регистрации смены", [
        ("Оператор", "Форма эксплуатации", "Сохранить показания"),
        ("FleetClient", "FleetOperations", "Проверка смены"),
        ("FleetOperations", "FleetStore", "Смена, план, очередь"),
        ("FleetStore", "SQLite", "Фиксация транзакции"),
    ]),
    ("UML/08-completion", "Последовательность завершения ТО", [
        ("Исполнитель", "Карточка работы", "Завершить"),
        ("FleetOperations", "Проверка статуса", "Списание резервов"),
        ("FleetOperations", "Показания после ТО", "Следующий цикл"),
        ("FleetStore", "База данных", "Фиксация транзакции"),
    ]),
    ("UML/09-sync", "Последовательность обмена данными", [
        ("Клиент", "Читает локальную очередь", "POST /sync"),
        ("API", "Проверяет роль и версию", "Применяет или отклоняет"),
        ("API", "Повтор того же ID", "Возвращает квитанцию"),
        ("Клиент", "Подтверждает локальную очередь", "Данные сервера"),
        ("Инженер или администратор", "GET /fleet/changes", "Только изменённые строки"),
        ("Версия разошлась", "Сохраняет локальную очередь", "Показывает конфликт"),
    ]),
    ("UML/10-repair", "Переходы заявки на ремонт", [
        ("Новая", "Диагностика", "Уточнение причины"),
        ("Диагностика", "Ожидает запчастей / назначена", "Подготовка"),
        ("Ожидает / назначена", "В ремонте", "Фиксация работ"),
        ("В ремонте", "Проверка", "Подтверждение результата"),
        ("В ремонте / проверка", "Завершена", "Фиксация результата"),
        ("Любая активная", "Отменена", "Причина отмены"),
    ]),
    ("Architecture/11-navigation", "Навигация клиента", [
        ("Обзор", "Готовность и расходы", "Ближайшие работы"),
        ("Техника", "Поиск и фильтры", "Паспорт / наработка"),
        ("План ТО", "Фильтры по состоянию", "Назначить / выполнить"),
        ("Разделы", "Ремонт, регламенты, склад", "Справочники и отчёты"),
        ("Разделы", "Подключение", "Учебный режим / обмен"),
    ])
]

for name, title, rows in VIEWS:
    target = (OUT / name).with_suffix(".svg")
    target.parent.mkdir(parents=True, exist_ok=True)
    total = 90 + len(rows) * 72
    svg = [
        f'<svg xmlns="http://www.w3.org/2000/svg" width="1000" height="{total}" viewBox="0 0 1000 {total}">',
        '<defs><marker id="arrow" markerWidth="8" markerHeight="8" refX="7" refY="4" orient="auto" markerUnits="strokeWidth"><path d="M0,0 L8,4 L0,8 Z" fill="#397554"/></marker></defs>',
        f'<rect width="1000" height="{total}" fill="#f3f6f1"/>',
        f'<text x="35" y="46" font-family="Arial,sans-serif" font-size="29" font-weight="bold" fill="#172f25">{escape(title)}</text>',
    ]
    for row, values in enumerate(rows):
        y = 68 + row * 72
        for column, value in enumerate(values):
            x = 35 + column * 323
            fill = "#174632" if column == 0 else "#ffffff"
            ink = "#ffffff" if column == 0 else "#1b3828"
            if column:
                svg.append(f'<path d="M{x-43} {y+25} H{x-9}" stroke="#397554" stroke-width="2" marker-end="url(#arrow)"/>')
            svg.append(f'<rect x="{x}" y="{y}" width="280" height="50" rx="9" fill="{fill}" stroke="#bdd0c3"/>')
            svg.append(f'<text x="{x+140}" y="{y+31}" text-anchor="middle" fill="{ink}" font-family="Arial,sans-serif" font-size="16">{escape(value)}</text>')
    target.write_text("\n".join(svg + ["</svg>"]), encoding="utf-8")
