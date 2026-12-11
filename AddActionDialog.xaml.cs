using System.Windows;
using System.Windows.Controls;
using ExplorerWorkspaces.Models;

namespace ExplorerWorkspaces;

public partial class AddActionDialog : Window
{
    public WorkspaceItem? ResultItem { get; private set; }
    private readonly WorkspaceItem? _editItem;

    public AddActionDialog(WorkspaceItem? editItem = null)
    {
        InitializeComponent();
        _editItem = editItem;
        if (_editItem != null)
        {
            Title = "Edit Item";
            HeaderText.Text = "Edit item";
            OkButton.Content = "Save";
            // Prefill
            NameBox.Text = _editItem.Name;
            PathBox.Text = _editItem.Path;
            CommandBox.Text = _editItem.Command;
            ArgsBox.Text = _editItem.Arguments;
            SelectKind(_editItem.Kind);
        }
        UpdateLabels();
    }

    private void SelectKind(string kind)
    {
        var normalized = kind?.Trim().ToLowerInvariant() ?? "terminal-cmd";
        if (normalized == "file") normalized = "folder"; // map to folder/file option

        for (int i = 0; i < TypeBox.Items.Count; i++)
        {
            if (TypeBox.Items[i] is ComboBoxItem cbi && string.Equals(cbi.Tag as string, normalized, System.StringComparison.OrdinalIgnoreCase))
            {
                TypeBox.SelectedIndex = i;
                return;
            }
        }
    }

    private void TypeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (IsLoaded) UpdateLabels();
    }

    private string SelectedKind()
    {
        if (TypeBox.SelectedItem is ComboBoxItem cbi && cbi.Tag is string tag) return tag;
        return "terminal-cmd";
    }

    private void UpdateLabels()
    {
        var kind = SelectedKind();
        if (PathLabel == null) return; // not initialized yet
        switch (kind)
        {
            case "terminal-cmd":
                PathLabel.Text = "Working directory";
                CommandLabel.Text = "Command to run (e.g. npm run dev, dotnet watch run)";
                ArgsLabel.Visibility = Visibility.Collapsed;
                ArgsBox.Visibility = Visibility.Collapsed;
                CommandBox.Visibility = Visibility.Visible;
                CommandLabel.Visibility = Visibility.Visible;
                break;
            case "terminal-tab":
                PathLabel.Text = "Working directory";
                CommandLabel.Text = "Shell / executable (e.g. powershell.exe, cmd.exe)";
                ArgsLabel.Text = "Arguments (optional)";
                ArgsLabel.Visibility = Visibility.Visible;
                ArgsBox.Visibility = Visibility.Visible;
                CommandBox.Visibility = Visibility.Visible;
                CommandLabel.Visibility = Visibility.Visible;
                break;
            case "command":
                PathLabel.Text = "Working directory (optional)";
                CommandLabel.Text = "Program / command (e.g. code, wt.exe, build.bat)";
                ArgsLabel.Text = "Arguments (optional)";
                ArgsLabel.Visibility = Visibility.Visible;
                ArgsBox.Visibility = Visibility.Visible;
                CommandBox.Visibility = Visibility.Visible;
                CommandLabel.Visibility = Visibility.Visible;
                break;
            case "url":
                PathLabel.Text = "URL";
                CommandLabel.Visibility = Visibility.Collapsed;
                CommandBox.Visibility = Visibility.Collapsed;
                ArgsLabel.Visibility = Visibility.Collapsed;
                ArgsBox.Visibility = Visibility.Collapsed;
                break;
            case "folder":
            case "file":
                PathLabel.Text = "Folder or file path";
                CommandLabel.Visibility = Visibility.Collapsed;
                CommandBox.Visibility = Visibility.Collapsed;
                ArgsLabel.Visibility = Visibility.Collapsed;
                ArgsBox.Visibility = Visibility.Collapsed;
                break;
        }
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        var kind = SelectedKind();
        var name = NameBox.Text.Trim();
        var path = PathBox.Text.Trim().Trim('"');
        var command = CommandBox.Text.Trim();
        var args = ArgsBox.Text.Trim();

        if (string.IsNullOrWhiteSpace(name))
        {
            // Auto-name
            name = kind switch
            {
                "url" => string.IsNullOrWhiteSpace(path) ? "URL" : path,
                "terminal-cmd" => string.IsNullOrWhiteSpace(command) ? "Terminal" : command,
                "terminal-tab" => string.IsNullOrWhiteSpace(path) ? (string.IsNullOrWhiteSpace(command) ? "Terminal Tab" : command) : path.TrimEnd('\\'),
                _ => string.IsNullOrWhiteSpace(command) ? "Command" : command
            };
        }

        if (kind == "url" && string.IsNullOrWhiteSpace(path))
        {
            System.Windows.MessageBox.Show("Enter a URL.", "Add Action", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (kind == "terminal-cmd" && string.IsNullOrWhiteSpace(command) && string.IsNullOrWhiteSpace(path))
        {
            System.Windows.MessageBox.Show("Enter a working directory or command.", "Add Action", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (kind == "command" && string.IsNullOrWhiteSpace(command))
        {
            System.Windows.MessageBox.Show("Enter a command/program.", "Add Action", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if ((kind == "folder" || kind == "file") && string.IsNullOrWhiteSpace(path))
        {
            System.Windows.MessageBox.Show("Enter a folder or file path.", "Add Action", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (_editItem != null)
        {
            _editItem.Name = name;
            _editItem.Kind = kind;
            _editItem.Path = path;
            _editItem.Command = command;
            _editItem.Arguments = args;
            ResultItem = _editItem;
        }
        else
        {
            ResultItem = new WorkspaceItem
            {
                Name = name,
                Kind = kind,
                Path = path,
                Command = command,
                Arguments = args,
                Color = kind == "terminal-cmd" ? "#4C8DFF" : (kind == "terminal-tab" ? "#8B5CF6" : (kind == "url" ? "#2EAD6D" : (kind == "command" ? "#D4A017" : "#DCB67A")))
            };
        }

        DialogResult = true;
        Close();
    }
}





