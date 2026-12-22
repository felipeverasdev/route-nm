using RouteNm.Core.Models;
using RouteNm.Core.Services;

namespace RouteNm.App.ViewModels;

public sealed class HistoryItemViewModel : ObservableObject
{
    private bool _spellIcaoAloud;

    public HistoryItemViewModel(RouteCalculationResult result, bool spellIcaoAloud)
    {
        Result = result ?? throw new ArgumentNullException(nameof(result));
        _spellIcaoAloud = spellIcaoAloud;
    }

    public RouteCalculationResult Result { get; }

    public string DisplayLabel => RouteResultFormatter.FormatHistoryItemLabel(Result);

    public string SubLabel => $"{Result.Origin.Name} → {Result.Destination.Name}";

    public string AccessibleName => RouteResultFormatter.FormatHistoryItemAccessibleName(Result, _spellIcaoAloud);

    public void UpdateSpellIcao(bool spellIcaoAloud)
    {
        if (_spellIcaoAloud != spellIcaoAloud)
        {
            _spellIcaoAloud = spellIcaoAloud;
            OnPropertyChanged(nameof(AccessibleName));
        }
    }
}
