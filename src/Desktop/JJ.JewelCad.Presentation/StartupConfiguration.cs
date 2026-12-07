using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace JJ.JewelCad.Presentation;

/// <summary>Collects public deployment settings without bypassing host validation.</summary>
public static class StartupConfiguration
{
    public static bool EnsureConfigured(string product)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
        var json = JsonNode.Parse(File.ReadAllText(path)) as JsonObject
            ?? throw new InvalidDataException("Expected an application configuration object.");
        // Environment overrides remain authoritative; do not overwrite them.
        var url = Environment.GetEnvironmentVariable("Supabase__ProjectUrl") ?? json["Supabase"]?["ProjectUrl"]?.GetValue<string>();
        var key = Environment.GetEnvironmentVariable("Supabase__PublicKey") ?? json["Supabase"]?["PublicKey"]?.GetValue<string>();
        if (!string.IsNullOrWhiteSpace(url) && !string.IsNullOrWhiteSpace(key)) return true;

        var panel = new StackPanel { Margin = new Thickness(20) };
        var window = new Window
        {
            Title = product + " — first-run configuration", Width = 540, SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Content = panel
        };
        panel.Children.Add(new TextBlock
        {
            Text = "Enter your deployment's public Supabase settings. Ask your application administrator for these values. Never enter a service-role key, secret key or database password. This does not grant a license or Owner access.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12)
        });
        panel.Children.Add(new TextBlock { Text = "Supabase project URL (HTTPS)" });
        var urlInput = new TextBox { Text = url ?? "", Margin = new Thickness(0, 4, 0, 12) };
        panel.Children.Add(urlInput);
        panel.Children.Add(new TextBlock { Text = "Public anon / publishable key" });
        var keyInput = new PasswordBox { Password = key ?? "", Margin = new Thickness(0, 4, 0, 12) };
        panel.Children.Add(keyInput);
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) };
        panel.Children.Add(error);
        var save = new Button { Content = "Save and start", Padding = new Thickness(16, 6, 16, 6), HorizontalAlignment = HorizontalAlignment.Right };
        panel.Children.Add(save);
        save.Click += (_, _) =>
        {
            var projectUrl = urlInput.Text.Trim();
            var publicKey = keyInput.Password.Trim();
            if (!Uri.TryCreate(projectUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
                !string.IsNullOrEmpty(uri.UserInfo) || string.IsNullOrWhiteSpace(publicKey) ||
                publicKey.Contains("secret", StringComparison.OrdinalIgnoreCase) || publicKey.Contains("service_role", StringComparison.OrdinalIgnoreCase))
            {
                error.Text = "A valid HTTPS project URL and public client key are required. Secret/service-role keys are forbidden.";
                return;
            }
            try
            {
                json["Supabase"] = new JsonObject { ["ProjectUrl"] = projectUrl, ["PublicKey"] = publicKey };
                var temporary = path + ".tmp";
                File.WriteAllText(temporary, json.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
                File.Move(temporary, path, true);
                window.DialogResult = true;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                error.Text = "Cannot save appsettings.json. Check write permission in the application installation folder.";
            }
        };
        return window.ShowDialog() == true;
    }

    public static string DescribeFailure(string product, Exception exception)
    {
        // Do not persist exception messages/values: provider errors can contain credentials.
        var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), product, "Diagnostics");
        var path = Path.Combine(directory, "startup-error.txt");
        try
        {
            Directory.CreateDirectory(directory);
            using var writer = new StreamWriter(path, false);
            writer.WriteLine(DateTimeOffset.UtcNow.ToString("O"));
            for (Exception? current = exception; current is not null; current = current.InnerException)
            {
                writer.WriteLine(current.GetType().FullName);
                writer.WriteLine(current.StackTrace);
            }
            return $"{product} could not start. Check appsettings.json and deployment configuration.\n\nSafe technical diagnostics (no configuration values):\n{path}";
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            return $"{product} could not start ({exception.GetType().Name}). Diagnostics could not be saved. Check installation-folder permissions and appsettings.json.";
        }
    }
}
