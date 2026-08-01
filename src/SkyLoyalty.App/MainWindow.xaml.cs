using System.Text;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using SkyLoyalty.App.ViewModels;
using Key = System.Windows.Input.Key;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using TextCompositionEventArgs = System.Windows.Input.TextCompositionEventArgs;

namespace SkyLoyalty.App;

public partial class MainWindow : Window
{
    // Keyboard-wedge scanner capture: characters delivered in <50 ms bursts
    // are treated as scanner input; the string is dispatched on Enter (§8).
    private readonly StringBuilder _scanBuffer = new();
    private DateTime _lastKey = DateTime.MinValue;
    private static readonly TimeSpan MaxScannerInterval = TimeSpan.FromMilliseconds(50);

    public MainWindow()
    {
        InitializeComponent();
        PreviewTextInput += OnPreviewTextInput;
        PreviewKeyDown += OnPreviewKeyDown;
    }

    private void OnPreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        var now = DateTime.UtcNow;
        var gap = now - _lastKey;
        _lastKey = now;

        if (gap > MaxScannerInterval && _scanBuffer.Length > 0)
        {
            _scanBuffer.Clear();
        }
        _scanBuffer.Append(e.Text);
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        if (_scanBuffer.Length < 4) return;

        var buffered = _scanBuffer.ToString();
        _scanBuffer.Clear();

        // Only treat as scan when the buffer looks like a code/URL, not typed text.
        if (!buffered.Contains("SKY-", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var vm = App.Services.GetRequiredService<CustomersListViewModel>();
        vm.HandleScannedPayload(buffered);
        e.Handled = true;
    }
}
