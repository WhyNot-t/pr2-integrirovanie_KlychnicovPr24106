using System;
using System.Collections.Generic;
using System.Linq;

namespace Factory.Wpf
{
    internal sealed class Field
    {
        public Field(string name, string title, string kind = "text", bool optional = false,
            string choicesSql = null, string[] choices = null, object initial = null)
        {
            Name = name;
            Title = title;
            Kind = kind;
            Optional = optional;
            ChoicesSql = choicesSql;
            Choices = choices;
            Initial = initial;
        }

        public string Name { get; }
        public string Title { get; }
        public string Kind { get; }
        public bool Optional { get; }
        public string ChoicesSql { get; }
        public string[] Choices { get; }
        public object Initial { get; }
    }

    internal sealed class Section
    {
        public Section(string group, string title, string table, string permission, Field[] fields, string sql = null)
        {
            Group = group;
            Title = title;
            Table = table;
            Permission = permission;
            Fields = fields;
            Sql = sql ?? "SELECT t.id AS _id,t.xmin::text AS _version," +
                string.Join(",", fields.Select(f => "t." + f.Name + " AS \"" + f.Title + "\"")) +
                " FROM " + table + " t ORDER BY t.id DESC";
        }

        public string Group { get; }
        public string Title { get; }
        public string Table { get; }
        public string Permission { get; }
        public Field[] Fields { get; }
        public string Sql { get; }
        public bool Editable => Fields.Length > 0;
        public override string ToString() => Title;
    }

    internal static class Sections
    {
        private const string Catalog = "Справочники";
        private const string Supply = "Закупки и склад";
        private const string Production = "Производство";
        private const string Admin = "Администрирование";
        public const string Clients = "SELECT id,name FROM client ORDER BY name";
        public const string Suppliers = "SELECT id,name FROM supplier ORDER BY name";
        public const string Materials = "SELECT id,code||' — '||name FROM material ORDER BY code";
        public const string Products = "SELECT id,sku||' — '||name FROM product ORDER BY sku";
        public const string Qualifications = "SELECT id,name FROM qualification ORDER BY name";
        public const string Employees = "SELECT id,number||' — '||full_name FROM employee ORDER BY number";
        public const string Equipment = "SELECT id,inventory_number||' — '||model FROM equipment ORDER BY inventory_number";
        public const string Routes = @"SELECT r.id,p.sku||' — '||p.name||' / '||r.name
            FROM tech_route r JOIN product p ON p.id=r.product_id ORDER BY p.sku,r.name";

        public static Field Text(string name, string title, bool optional = false) => new Field(name, title, optional: optional);
        public static Field Integer(string name, string title, int? initial = null) => new Field(name, title, "integer", initial: initial);
        public static Field Decimal(string name, string title, decimal? initial = null, int scale = 3) =>
            new Field(name, title, scale == 2 ? "price" : "decimal", initial: initial);
        public static Field Date(string name, string title) => new Field(name, title, "date", initial: DateTime.Today);
        public static Field YesNo(string name, string title) => new Field(name, title, "bool", initial: true);
        public static Field Select(string name, string title, params string[] choices) =>
            new Field(name, title, "select", choices: choices, initial: choices[0]);
        public static Field Link(string name, string title, string sql, bool optional = false) =>
            new Field(name, title, "link", optional, sql);

        private static Section Edit(string group, string title, string table, string permission, params Field[] fields)
        {
            return new Section(group, title, table, permission, fields);
        }

        private static Section Joined(string group, string title, string table, string permission, string sql, params Field[] fields)
        {
            return new Section(group, title, table, permission, fields, sql);
        }

        private static Section View(string group, string title, string key, string permission, string sql)
        {
            return new Section(group, title, key, permission, new Field[0], sql);
        }

        public static IList<Section> All { get; } = new List<Section>
        {
            View("Рабочий стол", "Сводка", "overview", null, @"SELECT 'Активные заказы производства' AS ""Показатель"", count(*) AS ""Количество""
                FROM production_order WHERE status NOT IN ('Отменён','Отгружен')
                UNION ALL SELECT 'Заказы с истёкшим дедлайном',count(*) FROM production_order
                    WHERE deadline<current_date AND status NOT IN ('Отменён','Отгружен')
                UNION ALL SELECT 'Позиции закупок к приёмке',count(*) FROM purchase_line l
                    WHERE l.quantity>(SELECT COALESCE(SUM(good_quantity+bad_quantity),0) FROM purchase_receipt WHERE line_id=l.id)
                UNION ALL SELECT 'Материалы ниже минимума',count(*) FROM material m WHERE m.minimum_stock >
                    (SELECT COALESCE(SUM(b.quantity),0) FROM stock_balance b JOIN warehouse w ON w.id=b.warehouse_id
                     WHERE b.material_id=m.id AND w.kind<>'Бракованный')
                UNION ALL SELECT 'Открытые записи о браке',count(*) FROM quality_defect WHERE resolved_at IS NULL"),
            Edit(Catalog, "Продукция", "product", "production", Text("sku","Артикул"),Text("name","Наименование"),
                Text("category","Категория"),Text("description","Описание",true),Text("unit","Единица"),YesNo("active","Активна")),
            Edit(Catalog, "Материалы", "material", "supply", Text("code","Код"),Text("name","Наименование"),
                Select("kind","Тип","Сырьё","Комплектующее"),Text("unit","Единица"),
                Decimal("minimum_stock","Минимальный остаток",0),Decimal("market_price","Рыночная цена",0,2)),
            Edit(Catalog, "Поставщики", "supplier", "supply", Text("tax_id","ИНН"),Text("name","Наименование"),
                Text("contacts","Контакты"),Integer("rating","Рейтинг от 1 до 5",5),Text("payment_terms","Условия оплаты")),
            Joined(Catalog,"Условия поставок","supplier_material","supply",
                @"SELECT t.id AS _id,t.xmin::text AS _version,s.name AS ""Поставщик"",m.name AS ""Материал"",
                  t.lead_days AS ""Срок, дней"",t.discount AS ""Скидка, %"",t.minimum_quantity AS ""Минимальная партия""
                  FROM supplier_material t JOIN supplier s ON s.id=t.supplier_id JOIN material m ON m.id=t.material_id ORDER BY s.name,m.name",
                Link("supplier_id","Поставщик",Suppliers),Link("material_id","Материал",Materials),
                Integer("lead_days","Срок, дней",0),Decimal("discount","Скидка, %",0,2),Decimal("minimum_quantity","Минимальная партия",1)),
            Edit(Catalog, "Сотрудники", "employee", "production", Text("number","Табельный номер"),Text("full_name","ФИО"),
                Text("job_title","Должность"),Text("department","Отдел"),Select("pay_type","Оплата","Почасовая","Оклад"),
                Decimal("pay_rate","Ставка",0,2),YesNo("active","Работает")),
            Edit(Catalog,"Квалификации","qualification","production",Text("name","Название")),
            Joined(Catalog,"Квалификации сотрудников","employee_qualification","production",
                @"SELECT t.id AS _id,t.xmin::text AS _version,e.full_name AS ""Сотрудник"",q.name AS ""Квалификация""
                  FROM employee_qualification t JOIN employee e ON e.id=t.employee_id
                  JOIN qualification q ON q.id=t.qualification_id ORDER BY e.full_name,q.name",
                Link("employee_id","Сотрудник",Employees),Link("qualification_id","Квалификация",Qualifications)),
            Edit(Catalog, "Оборудование", "equipment", "production", Text("inventory_number","Инвентарный номер"),
                Text("model","Модель"),Text("kind","Тип"),Text("specifications","Характеристики"),Date("commissioned_on","Дата ввода"),
                Select("status","Статус","В работе","В ремонте","На ТО","Списано"),Text("maintenance_schedule","График профилактики")),
            Edit(Catalog, "Клиенты", "client", "production", Text("name","Наименование"),Text("contacts","Контакты",true)),
            Edit(Supply,"Склады","warehouse","supply",Text("name","Название"),Select("kind","Тип","Основной","Временный","Бракованный")),
            View(Supply,"Заказы поставщикам","purchase_order","supply",
                @"SELECT o.id AS _id,o.id AS ""Заказ"",s.name AS ""Поставщик"",o.ordered_on AS ""Дата заказа"",o.expected_on AS ""План приёмки"",
                  CASE WHEN ls.lines=0 THEN 'Без позиций' WHEN ls.closed=ls.lines THEN 'Принят'
                       WHEN ls.started>0 THEN 'Частично принят' ELSE 'Ожидает приёмки' END AS ""Статус"",
                  COALESCE(ls.total,0) AS ""Сумма"" FROM purchase_order o JOIN supplier s ON s.id=o.supplier_id
                  CROSS JOIN LATERAL (SELECT count(*) AS lines,count(*) FILTER (WHERE r.received=l.quantity) AS closed,
                    count(*) FILTER (WHERE r.received>0) AS started,sum(l.quantity*l.unit_price) AS total
                    FROM purchase_line l CROSS JOIN LATERAL (SELECT COALESCE(SUM(good_quantity+bad_quantity),0) received
                    FROM purchase_receipt WHERE line_id=l.id) r WHERE l.order_id=o.id) ls ORDER BY o.id DESC"),
            View(Supply,"Позиции закупок","purchase_line","supply",
                @"SELECT l.id AS _id,l.order_id AS ""Заказ"",s.name AS ""Поставщик"",m.name AS ""Материал"",m.unit AS ""Единица"",
                  l.quantity AS ""Заказано"",COALESCE(r.good,0) AS ""Годно"",COALESCE(r.bad,0) AS ""Брак"",
                  l.quantity-COALESCE(r.good,0)-COALESCE(r.bad,0) AS ""Осталось принять"",l.unit_price AS ""Цена""
                  FROM purchase_line l JOIN material m ON m.id=l.material_id JOIN purchase_order o ON o.id=l.order_id
                  JOIN supplier s ON s.id=o.supplier_id LEFT JOIN LATERAL (SELECT SUM(good_quantity) AS good,
                  SUM(bad_quantity) AS bad FROM purchase_receipt WHERE line_id=l.id) r ON true ORDER BY l.id DESC"),
            View(Supply,"Журнал приёмки","purchase_receipt","supply",
                @"SELECT l.order_id AS ""Заказ"",m.name AS ""Материал"",r.received_at AS ""Дата и время"",
                  r.good_quantity AS ""Годно"",w.name AS ""Склад"",r.bad_quantity AS ""Брак"",b.name AS ""Склад брака"",
                  r.defect_note AS ""Причина брака"" FROM purchase_receipt r JOIN purchase_line l ON l.id=r.line_id
                  JOIN material m ON m.id=l.material_id LEFT JOIN warehouse w ON w.id=r.warehouse_id
                  LEFT JOIN warehouse b ON b.id=r.defect_warehouse_id ORDER BY r.id DESC"),
            View(Supply,"Остатки по складам","stock_balance","supply",
                @"SELECT w.name AS ""Склад"",w.kind AS ""Тип склада"",m.code AS ""Код"",m.name AS ""Материал"",
                  s.quantity AS ""Остаток"",m.unit AS ""Единица"" FROM stock_balance s JOIN warehouse w ON w.id=s.warehouse_id
                  JOIN material m ON m.id=s.material_id ORDER BY w.name,m.code"),
            Joined(Production,"Спецификации","bill_of_materials","production",
                @"SELECT t.id AS _id,t.xmin::text AS _version,p.name AS ""Продукция"",m.name AS ""Материал"",
                  t.quantity AS ""На изделие"",m.unit AS ""Единица"" FROM bill_of_materials t
                  JOIN product p ON p.id=t.product_id JOIN material m ON m.id=t.material_id ORDER BY p.name,m.name",
                Link("product_id","Продукция",Products),Link("material_id","Материал",Materials),Decimal("quantity","На изделие",1)),
            Joined(Production,"Технологические маршруты","tech_route","production",
                @"SELECT t.id AS _id,t.xmin::text AS _version,p.name AS ""Продукция"",t.name AS ""Маршрут""
                  FROM tech_route t JOIN product p ON p.id=t.product_id ORDER BY p.name,t.name",
                Link("product_id","Продукция",Products),Text("name","Название маршрута")),
            Joined(Production,"Операции маршрутов","tech_operation","production",
                @"SELECT t.id AS _id,t.xmin::text AS _version,p.sku AS ""Артикул"",r.name AS ""Маршрут"",t.position AS ""Порядок"",
                  t.name AS ""Операция"",q.name AS ""Квалификация"",t.equipment_kind AS ""Тип оборудования""
                  FROM tech_operation t JOIN tech_route r ON r.id=t.route_id JOIN product p ON p.id=r.product_id
                  LEFT JOIN qualification q ON q.id=t.qualification_id ORDER BY p.sku,r.name,t.position",
                Link("route_id","Маршрут",Routes),Integer("position","Порядок",1),Text("name","Операция"),
                Link("qualification_id","Квалификация",Qualifications,true),Text("equipment_kind","Тип оборудования",true)),
            View(Production,"Производственные заказы","production_order","production",
                @"SELECT o.id AS _id,o.resume_status AS _resume,o.id AS ""Заказ"",c.name AS ""Клиент"",p.name AS ""Продукция"",
                  r.name AS ""Маршрут"",o.quantity AS ""Количество"",o.priority AS ""Приоритет"",o.deadline AS ""Дедлайн"",
                  o.status AS ""Статус"" FROM production_order o JOIN client c ON c.id=o.client_id JOIN tech_route r ON r.id=o.route_id
                  JOIN product p ON p.id=r.product_id ORDER BY o.id DESC"),
            View(Production,"Потребность в материалах","requirements","production",
                @"WITH demand AS (SELECT m.id,sum(o.quantity*b.quantity) AS needed FROM production_order o
                    JOIN tech_route r ON r.id=o.route_id JOIN bill_of_materials b ON b.product_id=r.product_id
                    JOIN material m ON m.id=b.material_id WHERE o.status IN ('Запланирован','В работе','Приостановлен','Возврат на доработку') GROUP BY m.id)
                  SELECT m.code AS ""Код"",m.name AS ""Материал"",m.unit AS ""Единица"",d.needed AS ""По спецификациям"",
                    s.total AS ""Годный остаток"",greatest(d.needed-s.total,0) AS ""Дефицит"" FROM demand d JOIN material m ON m.id=d.id
                    CROSS JOIN LATERAL (SELECT COALESCE(sum(b.quantity),0) total FROM stock_balance b JOIN warehouse w ON w.id=b.warehouse_id
                    WHERE b.material_id=m.id AND w.kind<>'Бракованный') s ORDER BY m.code"),
            View(Production,"Этапы производства","production_stage","production",
                @"SELECT t.id AS _id,t.employee_id AS _employee,t.equipment_id AS _equipment,t.order_id AS ""Заказ"",
                  op.position AS ""Порядок"",op.name AS ""Операция"",t.status AS ""Статус"",e.full_name AS ""Сотрудник"",
                  eq.model AS ""Оборудование"" FROM production_stage t JOIN tech_operation op ON op.id=t.operation_id
                  LEFT JOIN employee e ON e.id=t.employee_id LEFT JOIN equipment eq ON eq.id=t.equipment_id ORDER BY t.order_id DESC,op.position"),
            View(Production,"Контроль брака","quality_defect","production",
                @"SELECT d.id AS _id,d.resolved_at AS _resolved,t.order_id AS ""Заказ"",op.name AS ""Операция"",d.recorded_at AS ""Зафиксировано"",
                  d.quantity AS ""Количество"",d.description AS ""Причина"",d.resolution AS ""Результат"",d.resolved_at AS ""Закрыто""
                  FROM quality_defect d JOIN production_stage t ON t.id=d.stage_id JOIN tech_operation op ON op.id=t.operation_id ORDER BY d.id DESC"),
            View(Production,"Трудозатраты","work_log","production",
                @"SELECT st.order_id AS ""Заказ"",op.name AS ""Операция"",e.full_name AS ""Сотрудник"",l.worked_on AS ""Дата"",l.minutes AS ""Минуты""
                  FROM work_log l JOIN production_stage st ON st.id=l.stage_id JOIN tech_operation op ON op.id=st.operation_id
                  JOIN employee e ON e.id=l.employee_id ORDER BY l.worked_on DESC,l.id DESC"),
            View(Production,"Наработка оборудования","equipment_usage_log","production",
                @"SELECT st.order_id AS ""Заказ"",op.name AS ""Операция"",e.inventory_number AS ""Инвентарный номер"",
                  e.model AS ""Оборудование"",l.used_on AS ""Дата"",l.minutes AS ""Минуты""
                  FROM equipment_usage_log l JOIN production_stage st ON st.id=l.stage_id JOIN tech_operation op ON op.id=st.operation_id
                  JOIN equipment e ON e.id=l.equipment_id ORDER BY l.used_on DESC,l.id DESC"),
            View(Admin,"Пользователи","app_user","admin",
                @"SELECT u.id AS _id,u.login AS ""Логин"",u.active AS ""Активен"",
                  string_agg(r.title,', ' ORDER BY r.title) AS ""Роли"" FROM app_user u LEFT JOIN user_role ur ON ur.user_id=u.id
                  LEFT JOIN app_role r ON r.code=ur.role_code GROUP BY u.id ORDER BY u.login")
        };
    }
}
