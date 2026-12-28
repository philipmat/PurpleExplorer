using System.ComponentModel;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace PurpleExplorer.Views;

internal sealed class MessageGridColumns : IDisposable
{
    private readonly DataGrid _grid;
    private readonly AppSettings _settings;
    private readonly bool _dlq;
    private readonly Func<Task> _selectColumns;
    private bool _applyingSettings;
    private bool _disposed;

    public MessageGridColumns(DataGrid grid, AppSettings settings, bool dlq, Func<Task> selectColumns)
    {
        _grid = grid;
        _settings = settings;
        _dlq = dlq;
        _selectColumns = selectColumns;

        _settings.PropertyChanged += SettingsOnPropertyChanged;
        _grid.ColumnReordered += GridOnColumnReordered;
        _grid.AddHandler(InputElement.ContextRequestedEvent, GridOnContextRequested, RoutingStrategies.Tunnel);
        ApplySettings();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _settings.PropertyChanged -= SettingsOnPropertyChanged;
        _grid.ColumnReordered -= GridOnColumnReordered;
        _grid.RemoveHandler(InputElement.ContextRequestedEvent, GridOnContextRequested);
    }

    private void SettingsOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        var propertyName = _dlq ? nameof(AppSettings.DlqMessageColumns) : nameof(AppSettings.ActiveMessageColumns);
        if (e.PropertyName == propertyName) ApplySettings();
    }

    private void ApplySettings()
    {
        if (_disposed) return;

        _applyingSettings = true;
        try
        {
            var byId = _grid.Columns.ToDictionary(column => column.SortMemberPath, StringComparer.Ordinal);
            int index = 0;
            foreach (var saved in _settings.GetMessageColumns(_dlq))
            {
                if (!byId.TryGetValue(saved.Id, out var column)) continue;
                column.IsVisible = saved.IsVisible;
                if (!saved.IsVisible) ClearSort(saved.Id);
                if (column.DisplayIndex != index) column.DisplayIndex = index;
                index++;
            }
        }
        finally
        {
            _applyingSettings = false;
        }
    }

    /// <summary>Removes the sort on a hidden column, which would otherwise order the grid with no visible cause.</summary>
    private void ClearSort(string columnId)
    {
        if (_grid.CollectionView?.SortDescriptions is not { } sorts) return;

        foreach (var sort in sorts.Where(sort => sort.PropertyPath == columnId).ToArray()) sorts.Remove(sort);
    }

    private void GridOnColumnReordered(object? sender, DataGridColumnEventArgs e)
    {
        if (!_applyingSettings) SaveColumns();
    }

    private void SaveColumns()
    {
        var columns = _grid.Columns
            .Where(column => !string.IsNullOrWhiteSpace(column.SortMemberPath))
            .OrderBy(column => column.DisplayIndex)
            .Select(column => new MessageColumn(column.SortMemberPath, column.IsVisible))
            .ToArray();
        _settings.SetMessageColumns(_dlq, columns);
    }

    private void GridOnContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        var header = (e.Source as Visual)?.FindAncestorOfType<DataGridColumnHeader>(includeSelf: true);
        if (header is null) return;

        var column = DataGridColumn.GetColumnContainingElement(header);
        if (column is null) return;

        var menu = new ContextMenu
        {
            ItemsSource = new object[]
            {
                CreateMenuItem("Sort Ascending", () => column.Sort(ListSortDirection.Ascending)),
                CreateMenuItem("Sort Descending", () => column.Sort(ListSortDirection.Descending)),
                new Separator(),
                CreateMenuItem("Hide Column", () =>
                {
                    column.IsVisible = false;
                    SaveColumns();
                }, _grid.Columns.Count(item => item.IsVisible) > 1),
                CreateMenuItem("Select Columns…", async () => await _selectColumns())
            }
        };
        header.ContextMenu = menu;
        menu.Open(header);
        e.Handled = true;
    }

    private static MenuItem CreateMenuItem(string header, Action action, bool isEnabled = true)
    {
        var item = new MenuItem { Header = header, IsEnabled = isEnabled };
        item.Click += (_, _) => action();
        return item;
    }
}
