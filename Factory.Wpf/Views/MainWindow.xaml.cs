using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace Factory.Wpf
{
    public partial class MainWindow : Window
    {
        private readonly Database database;
        private readonly User user;
        private readonly Workflow workflow;
        private Section current;
        private DataTable data;
        private DataRowView Selected => Records.SelectedItem as DataRowView;
        public bool Reauthenticate { get; private set; }

        internal MainWindow(Database database, User user)
        {
            this.database = database;
            this.user = user;
            workflow = new Workflow(database, user);
            InitializeComponent();
            UserLabel.Text = user.Login;
            AddNavigation();
        }

        private void AddNavigation()
        {
            RadioButton first = null;
            var groups = Sections.All.Where(s => s.Permission != "admin" || user.Can("admin")).GroupBy(s => s.Group);
            foreach (var group in groups)
            {
                Navigation.Children.Add(new TextBlock
                {
                    Text = group.Key, Foreground = (Brush)new BrushConverter().ConvertFromString("#AFC8D5"),
                    FontWeight = FontWeights.SemiBold, Margin = new Thickness(12,13,0,4)
                });
                foreach (var section in group)
                {
                    var item = new RadioButton
                    {
                        Content = section.Title, GroupName = "Sections", Style = (Style)FindResource("NavItem")
                    };
                    item.Checked += (sender, args) =>
                    {
                        current = section;
                        GroupLabel.Text = section.Group;
                        TitleLabel.Text = section.Title;
                        data = null;
                        Records.ItemsSource = null;
                        Search.Clear();
                        Refresh();
                    };
                    Navigation.Children.Add(item);
                    if (first == null)
                        first = item;
                }
            }
            Loaded += (sender, args) => first.IsChecked = true;
        }

        private void Refresh(string status = null)
        {
            var row = Selected;
            int? selectedId = row != null && row.Row.Table.Columns.Contains("_id") ? row.Row.Field<int?>("_id") : null;
            try
            {
                data = current.Permission == "admin"
                    ? database.Run(s => { user.Require(s, "admin"); return s.Read(current.Sql); })
                    : database.Read(current.Sql);
                ApplyFilter();
                if (selectedId.HasValue)
                    Records.SelectedItem = ((DataView)Records.ItemsSource).Cast<DataRowView>()
                        .FirstOrDefault(candidate => candidate.Row.Field<int>("_id") == selectedId.Value);
                StatusLabel.Text = status ?? "Обновлено в " + DateTime.Now.ToString("HH:mm");
            }
            catch (Exception ex)
            {
                data = null;
                ApplyFilter();
                StatusLabel.Text = Db.ErrorMessage(ex);
            }
            UpdateActions();
        }

        private void ApplyFilter()
        {
            if (data == null)
            {
                Records.ItemsSource = null;
                CountLabel.Text = "";
                EmptyLabel.Visibility = Visibility.Visible;
                return;
            }
            string search = Search.Text.Trim();
            var view = data;
            if (search.Length > 0)
            {
                view = data.Clone();
                var columns = data.Columns.Cast<DataColumn>().Where(column => !column.ColumnName.StartsWith("_")).ToArray();
                foreach (DataRow row in data.Rows)
                    if (columns.Any(column => Convert.ToString(row[column]).IndexOf(search, StringComparison.CurrentCultureIgnoreCase) >= 0))
                        view.ImportRow(row);
            }
            Records.ItemsSource = view.DefaultView;
            CountLabel.Text = string.Format("Записей: {0} из {1}", view.Rows.Count, data.Rows.Count);
            EmptyLabel.Text = search.Length == 0 ? "Нет записей" : "Совпадений нет";
            EmptyLabel.Visibility = view.Rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void Search_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (current != null)
                ApplyFilter();
        }

        private void Records_AutoGeneratingColumn(object sender, DataGridAutoGeneratingColumnEventArgs e)
        {
            if (e.PropertyName.StartsWith("_"))
            {
                e.Cancel = true;
                return;
            }
            e.Column.MinWidth = 80;
            e.Column.MaxWidth = 330;
            if (e.PropertyType == typeof(DateTime) || e.PropertyType == typeof(decimal) || e.PropertyType == typeof(bool))
            {
                var binding = new Binding("[" + e.PropertyName + "]") { ConverterCulture = CultureInfo.GetCultureInfo("ru-RU") };
                if (e.PropertyType == typeof(DateTime))
                    binding.StringFormat = e.PropertyName == "Дата и время" || e.PropertyName == "Закрыто" || e.PropertyName == "Зафиксировано"
                        ? "dd.MM.yyyy HH:mm" : "dd.MM.yyyy";
                else if (e.PropertyType == typeof(decimal))
                    binding.StringFormat = "0.###";
                else
                    binding.Converter = new BooleanLabel();
                e.Column = new DataGridTextColumn
                {
                    Header = e.Column.Header, Binding = binding, SortMemberPath = e.PropertyName,
                    MinWidth = 80, MaxWidth = 330
                };
            }
        }

        private void Records_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateActions();

        private void LogOut_Click(object sender, RoutedEventArgs e)
        {
            Reauthenticate = true;
            Close();
        }

        private void AddAction(string label, Action operation, bool enabled = true, bool primary = false)
        {
            var button = new Button
            {
                Content = label, Style = (Style)FindResource(primary ? "Primary" : "Action"), IsEnabled = enabled
            };
            button.Click += (sender, e) =>
            {
                try { operation(); }
                catch (Exception ex)
                {
                    MessageBox.Show(this, Db.ErrorMessage(ex), "Операция недоступна", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            };
            Actions.Children.Add(button);
        }

        private void UpdateActions()
        {
            if (current == null)
                return;
            Actions.Children.Clear();
            AddAction("Обновить", () => Refresh());
            if (data == null || !user.Can(current.Permission))
                return;
            var row = Selected;
            bool selected = row != null;
            if (current.Editable)
            {
                AddAction("Добавить", () => EditRecord(null), primary: true);
                AddAction("Изменить", () => EditRecord(row), selected);
                AddAction("Удалить", () => DeleteRecord(row), selected);
                return;
            }

            switch (current.Table)
            {
                case "purchase_order":
                    AddAction("Создать заказ", AddPurchaseOrder, primary: true);
                    AddAction("Добавить позицию", () => AddPurchaseLine(Id(row)), selected);
                    break;
                case "purchase_line":
                    AddAction("Принять поставку", () => Receive(Id(row)), selected && row.Row.Field<decimal>("Осталось принять") > 0, true);
                    break;
                case "production_order":
                    AddAction("Создать заказ", AddProductionOrder, primary: true);
                    AddAction("Изменить статус", () => ChangeOrderStatus(row), selected &&
                        Workflow.NextOrderStatuses(row.Row.Field<string>("Статус"), row.Row.Field<string>("_resume")).Length > 0);
                    AddAction("Показать этапы", () => NavigateToStages(Id(row)), selected);
                    break;
                case "production_stage":
                    string state = row?.Row.Field<string>("Статус");
                    string next = Workflow.NextStageStatus(state);
                    AddAction("Назначить ресурсы", () => Assign(row), selected && state != "Принят");
                    AddAction(next == null ? "Продвинуть этап" : "Статус: " + next, () =>
                    {
                        workflow.AdvanceStage(Id(row), state);
                        Refresh("Статус этапа обновлён.");
                    }, next != null, true);
                    AddAction("Зафиксировать брак", () => RecordDefect(Id(row)), state == "На проверке");
                    AddAction("Записать трудозатраты", () => LogTime(false, Id(row)), row?.Row.Field<int?>("_employee") != null && state != "Ожидает");
                    AddAction("Записать наработку", () => LogTime(true, Id(row)), row?.Row.Field<int?>("_equipment") != null && state != "Ожидает");
                    break;
                case "quality_defect":
                    AddAction("Закрыть брак", () => ResolveDefect(Id(row)), selected && row.Row.IsNull("_resolved"), true);
                    break;
                case "app_user":
                    AddAction("Добавить пользователя", () => EditAccount(null), primary: true);
                    AddAction("Изменить пользователя", () => EditAccount(row), selected);
                    break;
            }
        }

        private static int Id(DataRowView row) => row.Row.Field<int>("_id");

        private void NavigateToStages(int orderId)
        {
            var item = Navigation.Children.OfType<RadioButton>().First(button => Equals(button.Content, "Этапы производства"));
            item.IsChecked = true;
            if (data != null)
            {
                var view = data.DefaultView;
                view.RowFilter = "[Заказ] = " + orderId.ToString(CultureInfo.InvariantCulture);
                CountLabel.Text = string.Format("Этапов заказа № {0}: {1}", orderId, view.Count);
                EmptyLabel.Visibility = view.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                StatusLabel.Text = "Заказ № " + orderId + ". Чтобы показать все этапы, нажмите «Обновить».";
            }
        }

        private void ShowForm(string title, string feedback, Action<Dictionary<string, object>> save, params Field[] fields)
        {
            var form = new RecordForm(this, title, "Сохранить", save);
            foreach (var field in fields)
                form.AddField(field, database);
            if (form.ShowDialog() == true)
                Refresh(feedback);
        }

        private void EditRecord(DataRowView row)
        {
            var section = current;
            var id = row == null ? (int?)null : Id(row);
            string version = row?.Row.Field<string>("_version");
            var existing = id.HasValue ? database.Run(s => s.One("SELECT * FROM " + section.Table + " WHERE id=$1", id.Value)) : null;
            var form = new RecordForm(this, section.Title + (id.HasValue ? " — изменение" : " — добавление"), "Сохранить", values =>
            {
                database.Run(s =>
                {
                    user.Require(s, section.Permission);
                    var fields = section.Fields;
                    var parameters = fields.Select(f => values[f.Name]).ToList();
                    var placeholders = fields.Select((f, index) => "$" + (index + 1) + (f.Kind == "date" ? "::date" : "")).ToArray();
                    ProtectReferences(s, section.Table, id, values);
                    if (id.HasValue)
                    {
                        string assignments = string.Join(",", fields.Select((f, i) => f.Name + "=" + placeholders[i]));
                        parameters.Add(id.Value);
                        parameters.Add(version);
                        if (s.Write("UPDATE " + section.Table + " SET " + assignments + " WHERE id=$" +
                            (fields.Length + 1) + " AND xmin::text=$" + (fields.Length + 2), parameters.ToArray()) == 0)
                            throw new InvalidOperationException("Запись изменилась. Закройте форму и обновите список.");
                    }
                    else
                        s.Write("INSERT INTO " + section.Table + "(" + string.Join(",", fields.Select(f => f.Name)) +
                            ") VALUES (" + string.Join(",", placeholders) + ")", parameters.ToArray());
                    return true;
                }, true);
            });
            foreach (var field in section.Fields)
                form.AddField(field, database, existing?[field.Name], existing == null);
            if (form.ShowDialog() == true)
                Refresh("Запись сохранена.");
        }

        private static void ProtectReferences(Database.Session s, string table, int? id, Dictionary<string, object> values)
        {
            if (table == "tech_operation")
            {
                int route = RecordForm.Get<int>(values, "route_id");
                s.One("SELECT id FROM tech_route WHERE id=$1 FOR UPDATE", route);
                if (s.Value<bool>(@"SELECT EXISTS (SELECT 1 FROM production_order WHERE route_id=$1)
                    OR EXISTS (SELECT 1 FROM production_stage WHERE operation_id=$2::integer)", route, id))
                    throw new InvalidOperationException("Маршрут уже использован в заказе. Для изменения операций создайте новый маршрут.");
            }
            if (table == "tech_route" && id.HasValue)
            {
                var route = s.One("SELECT product_id FROM tech_route WHERE id=$1 FOR UPDATE", id.Value);
                if (route.Field<int>(0) != RecordForm.Get<int>(values,"product_id") &&
                    s.Value<bool>("SELECT EXISTS (SELECT 1 FROM production_order WHERE route_id=$1)", id.Value))
                    throw new InvalidOperationException("Маршрут уже использован в заказе. Для другой продукции создайте новый маршрут.");
            }
            if (table == "warehouse" && id.HasValue)
            {
                var warehouse = s.One("SELECT kind FROM warehouse WHERE id=$1 FOR UPDATE", id.Value);
                if (warehouse.Field<string>(0) != RecordForm.Get<string>(values,"kind") &&
                    s.Value<bool>("SELECT EXISTS (SELECT 1 FROM stock_balance WHERE warehouse_id=$1)", id.Value))
                    throw new InvalidOperationException("Тип склада с учтёнными остатками изменить нельзя.");
            }
        }

        private void DeleteRecord(DataRowView row)
        {
            if (MessageBox.Show(this, "Удалить выбранную запись?", "Удаление записи",
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                return;
            database.Run(s =>
            {
                user.Require(s, current.Permission);
                if (current.Table == "tech_operation")
                {
                    var operation = s.One("SELECT route_id FROM tech_operation WHERE id=$1", Id(row));
                    s.One("SELECT id FROM tech_route WHERE id=$1 FOR UPDATE", operation.Field<int>(0));
                }
                if (s.Write("DELETE FROM " + current.Table + " WHERE id=$1 AND xmin::text=$2",
                    Id(row), row.Row.Field<string>("_version")) == 0)
                    throw new InvalidOperationException("Запись изменилась. Обновите список.");
                return true;
            }, true);
            Refresh("Запись удалена.");
        }

        private void AddPurchaseOrder()
        {
            ShowForm("Заказ поставщику", "Заказ создан. Выберите его и добавьте позицию.", values =>
            {
                database.Run(s =>
                {
                    user.Require(s,"supply");
                    return s.Write("INSERT INTO purchase_order(supplier_id,ordered_on,expected_on) VALUES ($1,$2::date,$3::date)",
                        values["supplier"],values["ordered"],values["expected"]);
                }, true);
            }, Sections.Link("supplier","Поставщик",Sections.Suppliers), Sections.Date("ordered","Дата заказа"),
                Sections.Date("expected","Плановая дата приёмки"));
        }

        private void AddPurchaseLine(int id)
        {
            ShowForm("Позиция заказа № " + id, "Позиция добавлена.", v =>
                workflow.AddPurchaseLine(id, RecordForm.Get<int>(v,"material"), RecordForm.Get<decimal>(v,"quantity"), RecordForm.Get<decimal>(v,"price")),
                Sections.Link("material","Материал",Sections.Materials), Sections.Decimal("quantity","Количество"),
                Sections.Decimal("price","Цена за единицу",0,2));
        }

        private void Receive(int id)
        {
            ShowForm("Приёмка поставки", "Приёмка сохранена. Остатки обновлены.", v =>
                workflow.Receive(id, RecordForm.Get<decimal>(v,"good"), RecordForm.Get<decimal>(v,"bad"),
                    RecordForm.Get<int?>(v,"warehouse"), RecordForm.Get<int?>(v,"defect"), RecordForm.Get<string>(v,"note")),
                Sections.Decimal("good","Годное количество",0),
                Sections.Link("warehouse","Склад для годных материалов","SELECT id,name FROM warehouse WHERE kind<>'Бракованный' ORDER BY name",true),
                Sections.Decimal("bad","Бракованное количество",0),
                Sections.Link("defect","Склад брака","SELECT id,name FROM warehouse WHERE kind='Бракованный' ORDER BY name",true),
                Sections.Text("note","Причина брака",true));
        }

        private void AddProductionOrder()
        {
            ShowForm("Производственный заказ", "Заказ и этапы созданы.", v =>
                workflow.CreateProductionOrder(RecordForm.Get<int>(v,"client"), RecordForm.Get<int>(v,"route"),
                    RecordForm.Get<int>(v,"quantity"), RecordForm.Get<string>(v,"priority"), RecordForm.Get<DateTime>(v,"deadline")),
                Sections.Link("client","Клиент",Sections.Clients), Sections.Link("route","Продукция и маршрут",Sections.Routes),
                Sections.Integer("quantity","Количество",1), Sections.Select("priority","Приоритет","Обычный","Низкий","Высокий","Срочный"),
                Sections.Date("deadline","Дедлайн"));
        }

        private void ChangeOrderStatus(DataRowView row)
        {
            string state = row.Row.Field<string>("Статус");
            string[] next = Workflow.NextOrderStatuses(state, row.Row.Field<string>("_resume"));
            ShowForm("Статус заказа № " + Id(row), "Статус заказа обновлён.", v =>
                workflow.SetOrderStatus(Id(row), state, RecordForm.Get<string>(v,"status")),
                Sections.Select("status","Новый статус",next));
        }

        private void Assign(DataRowView row)
        {
            var form = new RecordForm(this,"Назначение ресурсов","Назначить", v =>
                workflow.Assign(Id(row), RecordForm.Get<int?>(v,"employee"), RecordForm.Get<int?>(v,"equipment")));
            form.AddField(Sections.Link("employee","Сотрудник",Sections.Employees,true), database, row["_employee"]);
            form.AddField(Sections.Link("equipment","Оборудование",Sections.Equipment,true), database, row["_equipment"]);
            if (form.ShowDialog() == true)
                Refresh("Ресурсы назначены.");
        }

        private void RecordDefect(int stage)
        {
            ShowForm("Фиксация брака", "Брак зарегистрирован. Этап передан на доработку.", v =>
                workflow.RecordDefect(stage, RecordForm.Get<int>(v,"quantity"), RecordForm.Get<string>(v,"reason")),
                Sections.Integer("quantity","Количество",1), Sections.Text("reason","Причина"));
        }

        private void ResolveDefect(int defect)
        {
            ShowForm("Результат доработки", "Запись о браке закрыта.", v =>
                workflow.ResolveDefect(defect, RecordForm.Get<string>(v,"resolution")),
                Sections.Text("resolution","Результат проверки после доработки"));
        }

        private void LogTime(bool equipment, int stage)
        {
            ShowForm(equipment ? "Наработка оборудования" : "Трудозатраты", "Запись добавлена.", v =>
                workflow.LogTime(equipment, stage, RecordForm.Get<DateTime>(v,"date"), RecordForm.Get<int>(v,"minutes")),
                Sections.Date("date","Дата"), Sections.Integer("minutes","Минуты"));
        }

        private void EditAccount(DataRowView row)
        {
            int? id = row == null ? (int?)null : Id(row);
            var roles = database.Read("SELECT code,title FROM app_role ORDER BY title").AsEnumerable().ToArray();
            var assigned = id.HasValue
                ? database.Read("SELECT role_code FROM user_role WHERE user_id=$1", id.Value).AsEnumerable()
                    .Select(entry => entry.Field<string>(0)).ToArray()
                : new[] { "view" };
            var form = new RecordForm(this, id.HasValue ? "Изменение пользователя" : "Новый пользователь", "Сохранить", v =>
                new Accounts(database).Save(user, RecordForm.Get<string>(v,"login"), RecordForm.Get<string>(v,"password"),
                    roles.Select(role => role.Field<string>("code")).Where(code => RecordForm.Get<bool>(v,code)).ToArray(),
                    RecordForm.Get<bool>(v,"active"), id));
            form.AddField(Sections.Text("login","Логин"), initial: row?["Логин"]);
            form.AddPassword("password", id.HasValue ? "Новый пароль (оставьте пустым для сохранения текущего)" : "Пароль (от 8 символов)");
            form.AddField(Sections.YesNo("active","Активная учётная запись"), initial: row?["Активен"]);
            foreach (var role in roles)
            {
                string code = role.Field<string>("code");
                form.AddField(Sections.YesNo(code,role.Field<string>("title")), initial: assigned.Contains(code));
            }
            if (form.ShowDialog() == true)
                Refresh("Учётная запись сохранена.");
        }

        private sealed class BooleanLabel : IValueConverter
        {
            public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
                => value is bool && (bool)value ? "Да" : "Нет";
            public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
                => Binding.DoNothing;
        }
    }
}
