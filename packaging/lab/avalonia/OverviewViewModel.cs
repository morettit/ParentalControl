using System.ComponentModel;
using System.Windows.Input;
using Avalonia;
using Avalonia.Styling;

namespace PcLab.Panoramica;

public enum OverviewSample
{
    Protected,
    NotInstalled,
    Unreachable
}

public sealed record RecentBlock(string WhenText, string Domain, string CategoryName);

public sealed class RelayCommand(Action<object?> execute) : ICommand
{
    public event EventHandler? CanExecuteChanged
    {
        add { }
        remove { }
    }

    public bool CanExecute(object? parameter) => true;

    public void Execute(object? parameter) => execute(parameter);
}

// The data of the Overview page with a fixed sample for each state of the protection: enough to
// check layout, themes, languages and accessibility without the service.
public sealed class OverviewViewModel : INotifyPropertyChanged
{
    private static readonly string[] Properties =
    [
        nameof(IsSuccess), nameof(IsWarning), nameof(IsError), nameof(StateTitle), nameof(StateDescription),
        nameof(ShowActivate), nameof(ShowCheckAgain), nameof(ShowDeactivate), nameof(BlockedToday),
        nameof(BlockedThisWeek), nameof(TopCategoryText), nameof(TopCategoryCountText), nameof(RecentBlocks),
        nameof(HasRecentBlocks), nameof(IsOverview), nameof(OtherPageTitle), nameof(SelectedLanguage)
    ];

    private OverviewSample _sample;
    private int _selectedPage;
    private int _themeIndex;

    public OverviewViewModel(OverviewSample sample)
    {
        _sample = sample;
        Texts.Changed += RaiseAll;
        CycleStateCommand = new RelayCommand(_ => Sample = (OverviewSample)(((int)_sample + 1) % 3));
        NavigateCommand = new RelayCommand(page => SelectedPage = int.Parse((string)page!));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ICommand CycleStateCommand { get; }

    public ICommand NavigateCommand { get; }

    public OverviewSample Sample
    {
        get => _sample;
        set
        {
            _sample = value;
            RaiseAll();
        }
    }

    public IReadOnlyList<LanguageOption> Languages => Texts.Languages;

    public LanguageOption SelectedLanguage
    {
        get => Texts.Languages.First(language => language.Code == Texts.Language);
        set
        {
            if (value is not null && value.Code != Texts.Language)
            {
                Texts.Load(value.Code);
            }
        }
    }

    public int ThemeIndex
    {
        get => _themeIndex;
        set
        {
            _themeIndex = value;
            Application.Current!.RequestedThemeVariant = value switch
            {
                1 => ThemeVariant.Light,
                2 => ThemeVariant.Dark,
                _ => ThemeVariant.Default
            };
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ThemeIndex)));
        }
    }

    public int SelectedPage
    {
        get => _selectedPage;
        set
        {
            _selectedPage = value;
            RaiseAll();
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedPage)));
        }
    }

    public bool IsOverview => _selectedPage == 0;

    public string OtherPageTitle => Texts.Get(_selectedPage switch
    {
        1 => "NavProtection",
        2 => "NavHistory",
        _ => "NavSettings"
    });

    public bool IsSuccess => _sample == OverviewSample.Protected;

    public bool IsWarning => _sample == OverviewSample.NotInstalled;

    public bool IsError => _sample == OverviewSample.Unreachable;

    public string StateTitle => Texts.Get(_sample switch
    {
        OverviewSample.Protected => "StateProtectedTitle",
        OverviewSample.NotInstalled => "StateNotInstalledTitle",
        _ => "StateServiceUnreachableTitle"
    });

    public string StateDescription => _sample switch
    {
        OverviewSample.Protected => Texts.Get("CategoriesTitle") + ": " + Texts.Format("CategoryCountText", 5, 8),
        OverviewSample.NotInstalled => Texts.Get("StateNotInstalledDescription"),
        _ => Texts.Get("StateServiceUnreachableDescription")
    };

    public bool ShowActivate => _sample == OverviewSample.NotInstalled;

    public bool ShowCheckAgain => _sample == OverviewSample.Unreachable;

    public bool ShowDeactivate => _sample == OverviewSample.Protected;

    public string BlockedToday => IsSuccess ? "12" : "0";

    public string BlockedThisWeek => IsSuccess ? "87" : "0";

    public string TopCategoryText => Texts.Get(IsSuccess ? "CategoryName.gambling" : "OverviewNoTopCategory");

    public string TopCategoryCountText => IsSuccess ? Texts.Format("BlocksMany", 41) : "";

    public IReadOnlyList<RecentBlock> RecentBlocks => IsSuccess
        ?
        [
            new("10:24", "casino.example.com", Texts.Get("CategoryName.gambling")),
            new("09:58", "phishing.example.net", Texts.Get("CategoryName.malware")),
            new("21:12", "social.example.org", Texts.Get("CategoryName.social"))
        ]
        : [];

    public bool HasRecentBlocks => IsSuccess;

    private void RaiseAll()
    {
        foreach (var property in Properties)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
        }
    }
}
