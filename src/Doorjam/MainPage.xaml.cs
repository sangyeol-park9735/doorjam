using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;

namespace Doorjam;

public sealed partial class MainPage : Page
{
    private const string Kept = "room";
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    private double _last;

    public MainPage()
    {
        Vm = new PlanViewModel(Layout.Decode(Link.Incoming) ?? Layout.Decode(ApplicationData.Current.LocalSettings.Values[Kept] as string));
        InitializeComponent();
        Plan.Attach(Vm);
        Plan.ListenOn(PlanHands);
        Curve.Attach(Vm);
        Curve.ListenOn(CurveHands);
        Vm.RoomChanged += () => ApplicationData.Current.LocalSettings.Values[Kept] = Vm.Room.Encode();
        _timer.Tick += (_, _) =>
        {
            var now = _clock.Elapsed.TotalSeconds;
            Plan.Settle();
            Vm.Tick(Math.Min(.1, now - _last));
            _last = now;
        };
        Loaded += (_, _) => { _last = _clock.Elapsed.TotalSeconds; _timer.Start(); };
        Unloaded += (_, _) => _timer.Stop();
    }

    public PlanViewModel Vm { get; }

    private Visibility Filled(string text) => text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    private bool Not(bool b) => !b;
    private Microsoft.UI.Xaml.Media.Brush VersusInk(bool sooner) => (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources[sooner ? "Teal" : "Orange"];

    private void OnRoom(object sender, RoutedEventArgs e) => Vm.Open(Layout.Rooms.First(r => r.Name == (string)((FrameworkElement)sender).Tag).Make());

    private void OnCopy(object sender, RoutedEventArgs e)
    {
        var data = new DataPackage();
        data.SetText(LinkBox.Text = Link.To(Vm.Room));
        Clipboard.SetContent(data);
        Vm.Shared = "Copied. Whoever opens it gets this exact room.";
    }

    private void OnPaste(object sender, RoutedEventArgs e)
    {
        if (Layout.Decode(LinkBox.Text) is { } room) { Vm.Open(room); Vm.Shared = "Opened."; }
        else Vm.Shared = "That is not a Doorjam link. Copy the whole address and paste it again.";
    }
}
