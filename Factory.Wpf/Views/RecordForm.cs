using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Factory.Wpf
{
    internal sealed class RecordForm : Window
    {
        private readonly StackPanel inputs = new StackPanel();
        private readonly Dictionary<string, Func<object>> readers = new Dictionary<string, Func<object>>();
        private readonly TextBlock error;
        public Dictionary<string, object> Values { get; private set; }

        public RecordForm(Window owner, string title, string submit, Action<Dictionary<string, object>> save = null)
        {
            if (owner != null)
                Owner = owner;
            Title = title;
            Width = 480;
            MaxHeight = Math.Min(740, SystemParameters.WorkArea.Height - 26);
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
            FontFamily = new FontFamily("Segoe UI");
            FontSize = 14;
            Foreground = Brush("#16283C");
            Background = Brushes.White;

            var root = new DockPanel { Margin = new Thickness(26) };
            Content = root;
            var heading = new TextBlock { Text = title, FontSize = 23, FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,0,0,16) };
            DockPanel.SetDock(heading, Dock.Top);
            root.Children.Add(heading);

            var footer = new StackPanel { Margin = new Thickness(0,14,0,0) };
            DockPanel.SetDock(footer, Dock.Bottom);
            root.Children.Add(footer);
            error = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Brush("#A52722"),
                Margin = new Thickness(0,0,0,10), Visibility = Visibility.Collapsed };
            footer.Children.Add(error);
            var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            footer.Children.Add(actions);
            var cancel = new Button { Content = "Отмена", IsCancel = true, Padding = new Thickness(14,6,14,6) };
            actions.Children.Add(cancel);
            var accept = new Button { Content = submit, IsDefault = true, Padding = new Thickness(16,6,16,6),
                Margin = new Thickness(10,0,0,0), Background = Brush("#0E695F"), Foreground = Brushes.White, BorderThickness = new Thickness(0) };
            accept.Click += (sender, args) =>
            {
                try
                {
                    Values = readers.ToDictionary(pair => pair.Key, pair => pair.Value());
                    save?.Invoke(Values);
                    DialogResult = true;
                }
                catch (Exception ex)
                {
                    error.Text = Db.ErrorMessage(ex);
                    error.Visibility = Visibility.Visible;
                }
            };
            actions.Children.Add(accept);
            root.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = inputs });
            Loaded += (sender, args) =>
            {
                if (inputs.Children.Count > 1)
                    ((UIElement)inputs.Children[1]).Focus();
            };
        }

        private static Brush Brush(string color) => (Brush)new BrushConverter().ConvertFromString(color);

        public void AddPassword(string name, string title, string initial = null)
        {
            var password = new PasswordBox { Password = initial ?? "", Padding = new Thickness(8,5,8,5), MinHeight = 32 };
            AddControl(title, password);
            readers[name] = () => password.Password;
        }

        public void AddField(Field field, Database database = null, object initial = null, bool useDefault = true)
        {
            var value = initial == DBNull.Value ? null : initial ?? (useDefault ? field.Initial : null);
            if (field.Kind == "link" || field.Kind == "select")
            {
                var options = new List<Option>();
                if (field.Optional)
                    options.Add(new Option(null, "—"));
                if (field.Kind == "link")
                    options.AddRange(database.Read(field.ChoicesSql).AsEnumerable()
                        .Select(row => new Option(row[0], row.Field<string>(1))));
                else
                    options.AddRange(field.Choices.Select(choice => new Option(choice, choice)));
                var combo = new ComboBox { ItemsSource = options, DisplayMemberPath = "Label", MinHeight = 32,
                    Padding = new Thickness(8,4,8,4), IsTextSearchEnabled = true };
                TextSearch.SetTextPath(combo, "Label");
                combo.SelectedItem = options.FirstOrDefault(option => Equals(option.Value, value));
                AddControl(field.Title, combo);
                readers[field.Name] = () =>
                {
                    var option = combo.SelectedItem as Option;
                    if (option == null && !field.Optional)
                        throw Missing(field);
                    return option?.Value;
                };
                return;
            }
            if (field.Kind == "date")
            {
                var date = new DatePicker { SelectedDate = (DateTime?)value, MinHeight = 32 };
                AddControl(field.Title, date);
                readers[field.Name] = () => date.SelectedDate ?? throw Missing(field);
                return;
            }
            if (field.Kind == "bool")
            {
                var check = new CheckBox { Content = field.Title, IsChecked = (bool?)value ?? false,
                    Margin = new Thickness(0,8,0,8), VerticalContentAlignment = VerticalAlignment.Center };
                inputs.Children.Add(check);
                readers[field.Name] = () => check.IsChecked == true;
                return;
            }
            var input = new TextBox { Text = Convert.ToString(value, CultureInfo.CurrentCulture), Padding = new Thickness(8,5,8,5),
                MinHeight = 32, MaxLength = field.Kind == "text" ? 1000 : 30 };
            AddControl(field.Title, input);
            readers[field.Name] = () => Parse(field, input.Text.Trim());
        }

        private void AddControl(string label, Control control)
        {
            inputs.Children.Add(new Label { Content = label, Target = control, Padding = new Thickness(0,4,0,3) });
            control.Margin = new Thickness(0,0,0,6);
            inputs.Children.Add(control);
        }

        private static Exception Missing(Field field) => new InvalidOperationException("Заполните поле «" + field.Title + "».");

        private static object Parse(Field field, string text)
        {
            if (text.Length == 0)
            {
                if (!field.Optional)
                    throw Missing(field);
                return null;
            }
            if (field.Kind == "integer")
            {
                int integer;
                if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out integer) && integer >= 0)
                    return integer;
                throw new InvalidOperationException("Введите целое неотрицательное число в поле «" + field.Title + "».");
            }
            if (field.Kind == "decimal" || field.Kind == "price")
            {
                decimal number;
                int scale = field.Kind == "price" ? 2 : 3;
                if (decimal.TryParse(text.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out number)
                    && decimal.Round(number, scale) == number)
                    return number;
                throw new InvalidOperationException("Допустимо неотрицательное число с точностью до " + scale +
                    " знаков в поле «" + field.Title + "».");
            }
            return text;
        }

        public static T Get<T>(Dictionary<string, object> values, string name) => (T)values[name];

        private sealed class Option
        {
            public Option(object value, string label)
            {
                Value = value;
                Label = label;
            }
            public object Value { get; }
            public string Label { get; }
        }
    }
}
