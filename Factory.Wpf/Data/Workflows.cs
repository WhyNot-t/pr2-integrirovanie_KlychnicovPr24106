using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;

namespace Factory.Wpf
{
    internal sealed class Workflow
    {
        private readonly Database database;
        private readonly User user;

        private static readonly Dictionary<string, string[]> OrderTransitions = new Dictionary<string, string[]>
        {
            ["Запланирован"] = new[] { "В работе", "Приостановлен", "Отменён" },
            ["В работе"] = new[] { "На контроле качества", "Приостановлен", "Отменён" },
            ["На контроле качества"] = new[] { "Готов к отгрузке", "Возврат на доработку", "Приостановлен", "Отменён" },
            ["Возврат на доработку"] = new[] { "В работе", "Приостановлен", "Отменён" },
            ["Готов к отгрузке"] = new[] { "Отгружен", "Возврат на доработку", "Отменён" }
        };

        public Workflow(Database database, User user)
        {
            this.database = database;
            this.user = user;
        }

        private void Change(string permission, Action<Database.Session> action)
        {
            database.Run(s =>
            {
                user.Require(s, permission);
                action(s);
                return true;
            }, true);
        }

        public void AddPurchaseLine(int order, int material, decimal quantity, decimal price)
        {
            Change("supply", s =>
            {
                int supplier = s.Value<int>("SELECT supplier_id FROM purchase_order WHERE id=$1 FOR UPDATE", order);
                var terms = s.Read("SELECT minimum_quantity FROM supplier_material WHERE supplier_id=$1 AND material_id=$2", supplier, material);
                if (terms.Rows.Count > 0 && quantity < terms.Rows[0].Field<decimal>(0))
                    throw new InvalidOperationException("Количество меньше минимальной партии поставщика.");
                s.Write("INSERT INTO purchase_line(order_id,material_id,quantity,unit_price) VALUES ($1,$2,$3,$4)",
                    order, material, quantity, price);
            });
        }

        public void Receive(int lineId, decimal good, decimal bad, int? warehouse, int? defectWarehouse, string note)
        {
            if (good < 0 || bad < 0 || good + bad == 0)
                throw new InvalidOperationException("Укажите фактически принятое количество.");
            if ((good > 0) != warehouse.HasValue || (bad > 0) != defectWarehouse.HasValue ||
                (bad > 0 && string.IsNullOrWhiteSpace(note)))
                throw new InvalidOperationException("Для каждой принимаемой партии выберите склад, а для брака укажите причину.");

            Change("supply", s =>
            {
                var line = s.One("SELECT material_id,quantity FROM purchase_line WHERE id=$1 FOR UPDATE", lineId);
                var received = s.Value<decimal>(@"SELECT COALESCE(SUM(good_quantity+bad_quantity),0)
                    FROM purchase_receipt WHERE line_id=$1", lineId);
                if (good + bad > line.Field<decimal>("quantity") - received)
                    throw new InvalidOperationException("Количество превышает непринятый остаток заказа.");
                if (warehouse.HasValue && s.Value<string>("SELECT kind FROM warehouse WHERE id=$1 FOR SHARE", warehouse.Value) == "Бракованный")
                    throw new InvalidOperationException("Для годных материалов выберите основной или временный склад.");
                if (defectWarehouse.HasValue && s.Value<string>("SELECT kind FROM warehouse WHERE id=$1 FOR SHARE", defectWarehouse.Value) != "Бракованный")
                    throw new InvalidOperationException("Для брака выберите склад брака.");

                s.Write(@"INSERT INTO purchase_receipt(line_id,good_quantity,bad_quantity,warehouse_id,defect_warehouse_id,defect_note)
                    VALUES ($1,$2,$3,$4,$5,$6)", lineId, good, bad, warehouse, defectWarehouse, note);
                int material = line.Field<int>("material_id");
                if (warehouse.HasValue)
                    AddStock(s, warehouse.Value, material, good);
                if (defectWarehouse.HasValue)
                    AddStock(s, defectWarehouse.Value, material, bad);
            });
        }

        private static void AddStock(Database.Session session, int warehouse, int material, decimal quantity)
        {
            session.Write(@"INSERT INTO stock_balance(warehouse_id,material_id,quantity) VALUES ($1,$2,$3)
                ON CONFLICT (warehouse_id,material_id) DO UPDATE SET quantity=stock_balance.quantity+excluded.quantity",
                warehouse, material, quantity);
        }

        public void CreateProductionOrder(int client, int route, int quantity, string priority, DateTime deadline)
        {
            Change("production", s =>
            {
                if (s.Read(@"SELECT r.id FROM tech_route r JOIN product p ON p.id=r.product_id
                    WHERE r.id=$1 AND p.active FOR UPDATE OF r", route).Rows.Count == 0)
                    throw new InvalidOperationException("Выберите маршрут действующей продукции.");
                int order = s.Value<int>(@"INSERT INTO production_order(client_id,route_id,quantity,priority,deadline)
                    VALUES ($1,$2,$3,$4,$5::date) RETURNING id", client, route, quantity, priority, deadline);
                if (s.Write(@"INSERT INTO production_stage(order_id,operation_id)
                    SELECT $1,id FROM tech_operation WHERE route_id=$2", order, route) == 0)
                    throw new InvalidOperationException("Сначала добавьте операции в технологический маршрут.");
            });
        }

        public static string[] NextOrderStatuses(string current, string resume)
        {
            if (current == "Приостановлен")
                return new[] { resume, "Отменён" };
            string[] next;
            return OrderTransitions.TryGetValue(current, out next) ? next : new string[0];
        }

        public void SetOrderStatus(int id, string expected, string next)
        {
            Change("production", s =>
            {
                var order = s.One("SELECT status,resume_status FROM production_order WHERE id=$1 FOR UPDATE", id);
                if (order.Field<string>("status") != expected ||
                    !NextOrderStatuses(expected, order.Field<string>("resume_status")).Contains(next))
                    throw new InvalidOperationException("Недоступный переход. Обновите список заказов.");
                if ((next == "На контроле качества" || next == "Готов к отгрузке") &&
                    s.Value<bool>("SELECT EXISTS (SELECT 1 FROM production_stage WHERE order_id=$1 AND status<>'Принят')", id))
                    throw new InvalidOperationException("Сначала завершите контроль качества всех этапов.");
                if (next == "Возврат на доработку")
                    s.Write(@"UPDATE production_stage SET status='На доработке' WHERE id=(
                        SELECT st.id FROM production_stage st JOIN tech_operation op ON op.id=st.operation_id
                        WHERE st.order_id=$1 ORDER BY op.position DESC LIMIT 1)", id);
                s.Write("UPDATE production_order SET status=$1,resume_status=$2 WHERE id=$3",
                    next, next == "Приостановлен" ? expected : null, id);
            });
        }

        private static DataRow OpenStage(Database.Session session, int id)
        {
            var order = session.One(@"SELECT po.status FROM production_order po JOIN production_stage st
                ON st.order_id=po.id WHERE st.id=$1 FOR UPDATE OF po", id);
            if (order.Field<string>("status") != "В работе" && order.Field<string>("status") != "Возврат на доработку")
                throw new InvalidOperationException("Этапы доступны, пока заказ в работе или на доработке.");
            return session.One(@"SELECT st.*,op.position,op.qualification_id,op.equipment_kind,po.quantity
                FROM production_stage st JOIN tech_operation op ON op.id=st.operation_id
                JOIN production_order po ON po.id=st.order_id WHERE st.id=$1", id);
        }

        private static void ValidateResources(Database.Session s, DataRow stage, int? employee, int? equipment)
        {
            int? qualification = stage.Field<int?>("qualification_id");
            string equipmentKind = stage.Field<string>("equipment_kind");
            if (employee.HasValue &&
                !s.Value<bool>(@"SELECT EXISTS (SELECT 1 FROM employee e WHERE e.id=$1 AND e.active
                   AND ($2::integer IS NULL OR EXISTS (SELECT 1 FROM employee_qualification q
                   WHERE q.employee_id=e.id AND q.qualification_id=$2)))", employee, qualification))
                throw new InvalidOperationException("Сотрудник должен работать и иметь необходимую квалификацию.");
            if (equipment.HasValue &&
                !s.Value<bool>(@"SELECT EXISTS (SELECT 1 FROM equipment WHERE id=$1 AND status='В работе'
                   AND ($2::text IS NULL OR kind=$2))", equipment, equipmentKind))
                throw new InvalidOperationException("Оборудование должно работать и соответствовать типу операции.");
        }

        public void Assign(int stageId, int? employee, int? equipment)
        {
            Change("production", s =>
            {
                var stage = OpenStage(s, stageId);
                if (stage.Field<string>("status") == "Принят")
                    throw new InvalidOperationException("Ресурсы принятого этапа зафиксированы.");
                ValidateResources(s, stage, employee, equipment);
                s.Write("UPDATE production_stage SET employee_id=$1,equipment_id=$2 WHERE id=$3", employee, equipment, stageId);
            });
        }

        public static string NextStageStatus(string status)
        {
            switch (status)
            {
                case "Ожидает":
                case "На доработке": return "В работе";
                case "В работе": return "На проверке";
                case "На проверке": return "Принят";
                default: return null;
            }
        }

        public void AdvanceStage(int id, string expected)
        {
            Change("production", s =>
            {
                var stage = OpenStage(s, id);
                string next = NextStageStatus(expected);
                if (stage.Field<string>("status") != expected || next == null)
                    throw new InvalidOperationException("Состояние этапа изменилось. Обновите список.");
                if (next == "В работе")
                {
                    if (s.Value<bool>(@"SELECT EXISTS (SELECT 1 FROM production_stage st JOIN tech_operation op
                        ON op.id=st.operation_id WHERE st.order_id=$1 AND op.position<$2 AND st.status<>'Принят')",
                        stage.Field<int>("order_id"), stage.Field<int>("position")))
                        throw new InvalidOperationException("Сначала завершите предыдущие этапы.");
                    int? employee = stage.Field<int?>("employee_id");
                    int? equipment = stage.Field<int?>("equipment_id");
                    if ((stage.Field<int?>("qualification_id").HasValue && !employee.HasValue) ||
                        (stage.Field<string>("equipment_kind") != null && !equipment.HasValue))
                        throw new InvalidOperationException("Назначьте ресурсы, требуемые технологической операцией.");
                    ValidateResources(s, stage, employee, equipment);
                }
                if (next == "Принят" && s.Value<bool>(@"SELECT EXISTS
                    (SELECT 1 FROM quality_defect WHERE stage_id=$1 AND resolved_at IS NULL)", id))
                    throw new InvalidOperationException("Сначала закройте зарегистрированный брак.");
                s.Write("UPDATE production_stage SET status=$1 WHERE id=$2", next, id);
            });
        }

        public void RecordDefect(int stageId, int quantity, string reason)
        {
            Change("production", s =>
            {
                var stage = OpenStage(s, stageId);
                string status = stage.Field<string>("status");
                if (status != "На проверке")
                    throw new InvalidOperationException("Зарегистрировать брак можно во время проверки этапа.");
                if (quantity > stage.Field<int>("quantity"))
                    throw new InvalidOperationException("Количество брака превышает количество изделий в заказе.");
                s.Write("INSERT INTO quality_defect(stage_id,quantity,description) VALUES ($1,$2,$3)", stageId, quantity, reason);
                s.Write("UPDATE production_stage SET status='На доработке' WHERE id=$1", stageId);
            });
        }

        public void ResolveDefect(int defectId, string resolution)
        {
            Change("production", s =>
            {
                int stageId = s.One("SELECT stage_id FROM quality_defect WHERE id=$1", defectId).Field<int>(0);
                var stage = OpenStage(s, stageId);
                if (stage.Field<string>("status") != "На проверке")
                    throw new InvalidOperationException("После доработки снова отправьте этап на проверку.");
                if (s.Write(@"UPDATE quality_defect SET resolution=$1,resolved_at=now()
                    WHERE id=$2 AND resolved_at IS NULL", resolution, defectId) == 0)
                    throw new InvalidOperationException("Запись о браке уже закрыта.");
            });
        }

        public void LogTime(bool equipment, int stageId, DateTime date, int minutes)
        {
            Change("production", s =>
            {
                var stage = OpenStage(s, stageId);
                int? resource = stage.Field<int?>(equipment ? "equipment_id" : "employee_id");
                if (!resource.HasValue)
                    throw new InvalidOperationException("Сначала назначьте ресурс на этапе.");
                if (stage.Field<string>("status") == "Ожидает")
                    throw new InvalidOperationException("Сначала начните этап.");
                string sql = equipment
                    ? "INSERT INTO equipment_usage_log(stage_id,equipment_id,used_on,minutes) VALUES ($1,$2,$3::date,$4)"
                    : "INSERT INTO work_log(stage_id,employee_id,worked_on,minutes) VALUES ($1,$2,$3::date,$4)";
                s.Write(sql, stageId, resource, date, minutes);
            });
        }
    }
}
