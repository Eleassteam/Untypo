using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Untypo.Setup;

internal sealed class Feed
{
    const string Project = "Eleassteam/Untypo";
    public sealed class Asset
    {
        public string name { get; set; }
        public string digest { get; set; }
    }
    public sealed class Release
    {
        public string tag_name { get; set; }
        public bool draft { get; set; }
        public bool prerelease { get; set; }
        public List<Asset> assets { get; set; }
    }

    internal string Version { get; private set; }
    internal string Sha { get; private set; }
    static string FileName(string version) => "Untypo-Portable-" + version + "-x64.zip";
    internal static bool Valid(string version) => version != null &&
        Regex.IsMatch(version, @"\A[0-9]{1,6}\.[0-9]{1,6}\.[0-9]{1,6}(-preview\.[0-9]{1,6})?\z");

    static Version Order(string version)
    {
        string[] parts = version.Replace("-preview.", ".").Split('.');
        return new Version(int.Parse(parts[0]), int.Parse(parts[1]), int.Parse(parts[2]),
            parts.Length == 4 ? int.Parse(parts[3]) : int.MaxValue);
    }
    internal static bool Newer(string candidate, string current) => Order(candidate) > Order(current);

    internal static Feed Select(string json, string current)
    {
        bool previews = current.Contains("-preview.");
        Feed best = null;
        foreach (var release in new JavaScriptSerializer().Deserialize<Release[]>(json))
        {
            if (release.draft || release.tag_name?.StartsWith("v", StringComparison.Ordinal) != true) continue;
            string v = release.tag_name.Substring(1);
            if (!previews && (release.prerelease || v.Contains("-preview."))) continue;
            if (!Valid(v) || !Newer(v, best?.Version ?? current)) continue;
            var asset = release.assets?.FirstOrDefault(a => a.name == FileName(v));
            if (asset?.digest != null && Regex.IsMatch(asset.digest, @"\Asha256:[0-9a-fA-F]{64}\z"))
                best = new Feed { Version = v, Sha = asset.digest.Substring(7).ToLowerInvariant() };
        }
        return best;
    }

    static HttpClient Client(int maxMiB)
    {
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(5), MaxResponseContentBufferSize = maxMiB * 1024 * 1024 };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("UntypoSetup/1");
        return client;
    }
    internal static async Task<Feed> FindAsync(string current)
    {
        using var client = Client(2);
        string json = await client.GetStringAsync("https://api.github.com/repos/" + Project + "/releases?per_page=30").ConfigureAwait(false);
        return Select(json, current);
    }
    internal async Task<Payload> DownloadAsync()
    {
        // Ignore supplied asset URLs. The tag and file name have a fixed grammar.
        using var client = Client(128);
        string link = "https://github.com/" + Project + "/releases/download/v" + Version + "/" + FileName(Version);
        return new Payload(Version, await client.GetByteArrayAsync(link).ConfigureAwait(false), Sha);
    }
}
