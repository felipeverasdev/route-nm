namespace RouteNm.App.Services;

public interface IAccessibilityAnnouncer
{
    void AnnouncePolite(string message);
    void AnnounceAssertive(string message);
}
