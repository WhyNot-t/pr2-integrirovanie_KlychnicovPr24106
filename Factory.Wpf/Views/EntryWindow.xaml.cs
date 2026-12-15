using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;

namespace Factory.Wpf
{
    /// <summary>
    /// Логика взаимодействия для EntryWindow.xaml
    /// </summary>
    public partial class EntryWindow : Window
    {
        public EntryWindow()
        {
            InitializeComponent();
        }

        private async void EntryWindow_Loaded(object sender, RoutedEventArgs e)
        {
            Loaded -= EntryWindow_Loaded;
            var application = Application.Current;
            application.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            try
            {
                var database = Db.Create();
                var accounts = new Accounts(database);
                bool firstRun = await Task.Run(() => accounts.IsEmpty());
                if (!IsLoaded)
                    return;

                Hide();
                do
                {
                    var login = new LoginWindow(accounts, firstRun);
                    if (login.ShowDialog() != true)
                        break;

                    firstRun = false;
                    var main = new MainWindow(database, login.User);
                    application.MainWindow = main;
                    main.ShowDialog();
                    if (!main.Reauthenticate)
                        break;
                }
                while (true);
            }
            catch (Exception ex)
            {
                MessageBox.Show(Db.ErrorMessage(ex), "Производство и логистика",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                application.Shutdown();
            }
        }
    }
}
