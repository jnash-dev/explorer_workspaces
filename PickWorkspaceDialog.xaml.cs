using System.Collections.Generic;
using System.Linq;
using System.Windows;
using ExplorerWorkspaces.Models;

namespace ExplorerWorkspaces;

public partial class PickWorkspaceDialog : Window
{
    private readonly List<WorkspaceGroup> _groups;
    public WorkspaceGroup? SelectedGroup => WorkspaceCombo.SelectedItem as WorkspaceGroup;
    public bool CreateNewRequested { get; private set; }
    public string? NewWorkspaceName { get; private set; }

    public PickWorkspaceDialog(IEnumerable<WorkspaceGroup> groups, string path)
    {
        InitializeComponent();
        _groups = groups.ToList();
        WorkspaceCombo.ItemsSource = _groups;
        if (_groups.Count > 0) WorkspaceCombo.SelectedIndex = 0;
        PathText.Text = path;
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedGroup == null && _groups.Count > 0)
        {
            System.Windows.MessageBox.Show("Select a workspace.", "Explorer Workspaces", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        DialogResult = true;
        Close();
    }

    private void NewWorkspace_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new InputDialog("New Workspace", "Workspace name:", "New Workspace") { Owner = this };
        if (dlg.ShowDialog() == true)
        {
            var name = dlg.ResultText.Trim();
            if (string.IsNullOrWhiteSpace(name)) return;
            var g = new WorkspaceGroup { Name = name };
            _groups.Add(g);
            WorkspaceCombo.Items.Refresh();
            WorkspaceCombo.SelectedItem = g;
            CreateNewRequested = true;
            NewWorkspaceName = name;
        }
    }
}

