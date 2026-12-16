using System.Windows;
using System.Windows.Controls;

namespace Plugins.MES.Views;

public static class PasswordBoxBinding
{
    public static readonly DependencyProperty BoundPasswordProperty =
        DependencyProperty.RegisterAttached(
            "BoundPassword",
            typeof(string),
            typeof(PasswordBoxBinding),
            new FrameworkPropertyMetadata(
                string.Empty,
                FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
                OnBoundPasswordChanged));

    private static readonly DependencyProperty IsUpdatingProperty =
        DependencyProperty.RegisterAttached(
            "IsUpdating",
            typeof(bool),
            typeof(PasswordBoxBinding),
            new PropertyMetadata(false));

    public static string GetBoundPassword(DependencyObject element) =>
        (string)element.GetValue(BoundPasswordProperty);

    public static void SetBoundPassword(DependencyObject element, string value) =>
        element.SetValue(BoundPasswordProperty, value);

    private static void OnBoundPasswordChanged(
        DependencyObject element,
        DependencyPropertyChangedEventArgs args)
    {
        if (element is not PasswordBox passwordBox)
            return;

        passwordBox.PasswordChanged -= OnPasswordChanged;
        passwordBox.PasswordChanged += OnPasswordChanged;

        var value = args.NewValue as string ?? string.Empty;
        if (passwordBox.Password == value)
            return;

        passwordBox.SetValue(IsUpdatingProperty, true);
        try
        {
            passwordBox.Password = value;
        }
        finally
        {
            passwordBox.SetValue(IsUpdatingProperty, false);
        }
    }

    private static void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        var passwordBox = (PasswordBox)sender;
        if ((bool)passwordBox.GetValue(IsUpdatingProperty))
            return;

        passwordBox.SetValue(IsUpdatingProperty, true);
        try
        {
            passwordBox.SetCurrentValue(BoundPasswordProperty, passwordBox.Password);
        }
        finally
        {
            passwordBox.SetValue(IsUpdatingProperty, false);
        }
    }
}
