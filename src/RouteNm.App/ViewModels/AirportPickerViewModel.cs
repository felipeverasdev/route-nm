using System.Collections.ObjectModel;
using RouteNm.Core.Models;
using RouteNm.Core.Services;

namespace RouteNm.App.ViewModels;

public sealed class AirportPickerViewModel : ObservableObject
{
    private IAirportCatalog? _catalog;
    private string _queryText = string.Empty;
    private Airport? _selectedAirport;
    private bool _isSuggestionsOpen;
    private bool _suppressQueryReaction;
    private bool _spellIcaoAloud;

    public AirportPickerViewModel(string roleName, bool spellIcaoAloud)
    {
        RoleName = roleName;
        _spellIcaoAloud = spellIcaoAloud;
    }

    public string RoleName { get; }

    public ObservableCollection<Airport> Suggestions { get; } = [];

    public string QueryText
    {
        get => _queryText;
        set
        {
            if (!SetProperty(ref _queryText, value))
            {
                return;
            }

            if (_suppressQueryReaction)
            {
                return;
            }

            if (_selectedAirport is not null && !string.Equals(value, _selectedAirport.DisplayLabel, StringComparison.Ordinal))
            {
                SetSelectedAirportInternal(null);
            }

            RefreshSuggestions(value);
        }
    }

    public Airport? SelectedAirport
    {
        get => _selectedAirport;
        private set => SetSelectedAirportInternal(value);
    }

    public bool HasSelectedAirport => _selectedAirport is not null;

    public bool IsSuggestionsOpen
    {
        get => _isSuggestionsOpen;
        set => SetProperty(ref _isSuggestionsOpen, value);
    }

    public string StatusText =>
        _selectedAirport is null
            ? "No airport selected. Type ICAO, IATA, name, or city."
            : $"{_selectedAirport.DisplayLabel} ({_selectedAirport.CoordinatesLabel})";

    public string StatusAccessibleText =>
        _selectedAirport is null
            ? $"{RoleName} airport not selected."
            : $"{RoleName} selected: {RouteResultFormatter.FormatAirportForScreenReader(_selectedAirport, _spellIcaoAloud)}";

    public void AttachCatalog(IAirportCatalog catalog)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        if (_selectedAirport is null && !string.IsNullOrWhiteSpace(_queryText))
        {
            RefreshSuggestions(_queryText);
        }
    }

    public void UpdateSpellIcao(bool spellIcaoAloud)
    {
        _spellIcaoAloud = spellIcaoAloud;
        OnPropertyChanged(nameof(StatusAccessibleText));
    }

    public void SelectAirport(Airport airport)
    {
        ArgumentNullException.ThrowIfNull(airport);
        _suppressQueryReaction = true;
        try
        {
            QueryText = airport.DisplayLabel;
            SetSelectedAirportInternal(airport);
            Suggestions.Clear();
            IsSuggestionsOpen = false;
        }
        finally
        {
            _suppressQueryReaction = false;
        }
    }

    public void SetAirport(Airport? airport, string? fallbackQueryText = null)
    {
        _suppressQueryReaction = true;
        try
        {
            if (airport is not null)
            {
                QueryText = airport.DisplayLabel;
                SetSelectedAirportInternal(airport);
            }
            else
            {
                QueryText = fallbackQueryText ?? string.Empty;
                SetSelectedAirportInternal(null);
            }

            Suggestions.Clear();
            IsSuggestionsOpen = false;
        }
        finally
        {
            _suppressQueryReaction = false;
        }
    }

    public bool TryResolveCurrentText()
    {
        if (_selectedAirport is not null)
        {
            return true;
        }

        if (_catalog is null || string.IsNullOrWhiteSpace(_queryText))
        {
            return false;
        }

        var exact = _catalog.FindByCode(_queryText);
        if (exact is not null)
        {
            SelectAirport(exact);
            return true;
        }

        var hits = _catalog.Search(_queryText, 2);
        if (hits.Count == 1)
        {
            SelectAirport(hits[0]);
            return true;
        }

        return false;
    }

    public void CloseSuggestions() => IsSuggestionsOpen = false;

    public void Clear()
    {
        _suppressQueryReaction = true;
        try
        {
            QueryText = string.Empty;
            SetSelectedAirportInternal(null);
            Suggestions.Clear();
            IsSuggestionsOpen = false;
        }
        finally
        {
            _suppressQueryReaction = false;
        }
    }

    private void RefreshSuggestions(string query)
    {
        Suggestions.Clear();

        if (_catalog is null || string.IsNullOrWhiteSpace(query))
        {
            IsSuggestionsOpen = false;
            return;
        }

        var matches = _catalog.Search(query, 20);
        foreach (var airport in matches)
        {
            Suggestions.Add(airport);
        }

        IsSuggestionsOpen = Suggestions.Count > 0;
    }

    private void SetSelectedAirportInternal(Airport? airport)
    {
        if (SetProperty(ref _selectedAirport, airport, nameof(SelectedAirport)))
        {
            OnPropertyChanged(nameof(HasSelectedAirport));
            OnPropertyChanged(nameof(StatusText));
            OnPropertyChanged(nameof(StatusAccessibleText));
        }
    }
}
