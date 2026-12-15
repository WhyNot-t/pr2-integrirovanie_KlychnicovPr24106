using System;
using System.Windows;

namespace Factory.Wpf
{
    public partial class LoginWindow : Window
    {
        private readonly Accounts accounts;
        private readonly bool firstRun;
        internal User User { get; private set; }

        internal LoginWindow(Accounts accounts, bool firstRun)
        {
            this.accounts = accounts;
            this.firstRun = firstRun;
            InitializeComponent();
            if (firstRun)
            {
                Title = Heading.Text = "Создание администратора";
                PasswordLabel.Content = "Пароль приложения (от 8 символов)";
                Submit.Content = "Создать и войти";
            }
        }

        private void Submit_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (firstRun)
                    accounts.Bootstrap(LoginInput.Text, PasswordInput.Password);
                User = accounts.SignIn(LoginInput.Text, PasswordInput.Password);
                DialogResult = true;
            }
            catch (Exception ex)
            {
                ErrorLabel.Text = Db.ErrorMessage(ex);
                ErrorLabel.Visibility = Visibility.Visible;
            }
        }
    }
}
