namespace JobRadar.Desktop;

public enum Destination { Local, Browser, Blocked }

public static class Navigation
{
    public static Destination Decide(Uri origin, string target, bool userInitiated)
    {
        if (!Uri.TryCreate(target, UriKind.Absolute, out var uri) ||
            uri.Scheme is not ("http" or "https") || uri.UserInfo.Length != 0)
            return Destination.Blocked;

        if (uri.Authority == origin.Authority && uri.Scheme == origin.Scheme)
            return Destination.Local;

        return userInitiated && !uri.IsLoopback ? Destination.Browser : Destination.Blocked;
    }
}
