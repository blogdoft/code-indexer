using System.Text.RegularExpressions;

namespace CodeSemanticIndexer.Cli;

/// <summary>
/// Parses a git remote URL - scp-like SSH shorthand (<c>git@host:owner/repo.git</c>), an explicit
/// <c>ssh://</c> URL, or an HTTP(S) URL - into <see cref="ParsedRemote"/>. Returns <see langword="null"/>
/// for anything it doesn't recognize rather than guessing.
/// </summary>
public static partial class GitRemoteUrlParser
{
    public static ParsedRemote? Parse(string remoteUrl)
    {
        if (string.IsNullOrWhiteSpace(remoteUrl))
        {
            return null;
        }

        var url = remoteUrl.Trim();

        string host;
        string path;

        // Only try the scp-like shorthand when the string has no "://" - otherwise a real URL like
        // "https://github.com/..." would itself match "<scheme>:<rest>" as a false positive.
        var scpMatch = url.Contains("://", StringComparison.Ordinal) ? null : ScpLikeUrlRegex().Match(url);
        if (scpMatch is { Success: true })
        {
            host = scpMatch.Groups["host"].Value;
            path = scpMatch.Groups["path"].Value;
        }
        else if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "ssh" or "http" or "https" or "git")
        {
            host = uri.Host;
            path = uri.AbsolutePath.Trim('/');
        }
        else
        {
            return null;
        }

        if (string.IsNullOrEmpty(host) || string.IsNullOrEmpty(path))
        {
            return null;
        }

        if (path.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
        {
            path = path[..^".git".Length];
        }

        var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length < 2)
        {
            return null;
        }

        return new ParsedRemote(host, string.Join('/', segments[..^1]), segments[^1]);
    }

    // git@host:owner/repo.git - the scp-like shorthand git itself accepts, distinct from a real
    // ssh:// URL because it has no "//" after the scheme-less "user@host:" prefix.
    [GeneratedRegex(@"^(?:[^@/]+@)?(?<host>[^:/]+):(?<path>.+)$")]
    private static partial Regex ScpLikeUrlRegex();
}
