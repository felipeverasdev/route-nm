using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace RouteNm.App.Services;

/// <summary>
/// Raises UI Automation LiveRegionChanged events on dedicated polite and assertive TextBlocks
/// so NVDA, JAWS, and Windows Narrator announce updates reliably.
/// </summary>
public sealed class WpfAccessibilityAnnouncer : IAccessibilityAnnouncer
{
    private sealed class ChannelState
    {
        public string LastMessage { get; set; } = string.Empty;
        public bool Toggle { get; set; }
    }

    private readonly ChannelState _politeState = new();
    private readonly ChannelState _assertiveState = new();
    private TextBlock? _politeElement;
    private TextBlock? _assertiveElement;

    public void Attach(TextBlock politeElement, TextBlock assertiveElement)
    {
        _politeElement = politeElement ?? throw new ArgumentNullException(nameof(politeElement));
        _assertiveElement = assertiveElement ?? throw new ArgumentNullException(nameof(assertiveElement));
    }

    public void AnnouncePolite(string message)
    {
        if (string.IsNullOrWhiteSpace(message) || _politeElement is null)
        {
            return;
        }

        Announce(_politeElement, message, _politeState);
    }

    public void AnnounceAssertive(string message)
    {
        if (string.IsNullOrWhiteSpace(message) || _assertiveElement is null)
        {
            return;
        }

        Announce(_assertiveElement, message, _assertiveState);
    }

    private static void Announce(TextBlock target, string message, ChannelState state)
    {
        void Invoke()
        {
            var payload = message;
            if (string.Equals(payload, state.LastMessage, StringComparison.Ordinal))
            {
                state.Toggle = !state.Toggle;
                payload = state.Toggle ? $"{message}\u200B" : message;
            }
            else
            {
                state.Toggle = false;
                state.LastMessage = message;
            }

            target.Text = payload;
            var peer = UIElementAutomationPeer.FromElement(target) ?? UIElementAutomationPeer.CreatePeerForElement(target);
            peer?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }

        if (target.Dispatcher.CheckAccess())
        {
            Invoke();
        }
        else
        {
            target.Dispatcher.BeginInvoke((Action)Invoke);
        }
    }
}
