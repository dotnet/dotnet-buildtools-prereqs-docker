// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Microsoft.DotNet.BuildToolsPrereqs.Docker.Tests;

/// <summary>
/// Validates the signing keys (trust anchors) that are checked in to the repository.
/// Run on demand with: ./run-tests.ps1 -OptionalArgs '--filter-class','*SigningKeyTests'
/// </summary>
public class SigningKeyTests
{
    private const string KeysDirectoryName = "signing-keys";
    private const string StagedKeysDirectoryName = ".signing-keys";
    private const string HashExtension = ".sha256";

    // Matches the ways a Dockerfile can obtain a key during the build:
    // - a download of a key file; detached signatures of an archive (e.g. foo.tar.xz.asc) are not keys
    // - any use of a keyserver, by URL or by option
    // - gpg fetching a key by ID or URL
    // - rpm importing a key from a URL
    private static readonly Regex s_keyDownloadRegex = new(
        @"(curl|wget)\b[^|;&]*https?://\S*(?<!\.tar\.\w+)(?<!\.tgz)(?<!\.txt)\.(asc|gpg|key|pub)\b" +
        @"|keyserver" +
        @"|--(recv|receive|fetch|locate)-keys?\b" +
        @"|\brpm(keys)?\b[^|;&]*--import\s+\S*https?://",
        RegexOptions.IgnoreCase);

    private static readonly Regex s_lineContinuationRegex = new(@"\\[ \t]*\r?\n");

    [Fact]
    public void KeysAreInSigningKeysDirectories()
    {
        string[] misplaced = GetRepoFiles("*.asc")
            .Where(key => Path.GetFileName(Path.GetDirectoryName(key)) != KeysDirectoryName)
            .ToArray();

        Assert.True(misplaced.Length == 0,
            $"The following signing keys are not in a {KeysDirectoryName} directory:{Environment.NewLine}" +
            string.Join(Environment.NewLine, misplaced));
    }

    [Fact]
    public void KeysMatchHashFiles()
    {
        List<string> failures = [];

        foreach (string key in GetSigningKeyPaths())
        {
            string keyFile = Path.Combine(Config.RepoDirectory, key);
            string hashFile = keyFile + HashExtension;
            if (!File.Exists(hashFile))
            {
                failures.Add($"{key}: {Path.GetFileName(hashFile)} is missing");
                continue;
            }

            // The same format that "sha256sum" writes and "sha256sum -c" reads
            string expected = $"{Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(keyFile)))}  {Path.GetFileName(keyFile)}";
            string actual = File.ReadAllText(hashFile).TrimEnd();
            if (actual != expected)
            {
                failures.Add($"{key}: {Path.GetFileName(hashFile)} contains '{actual}' but expected '{expected}'");
            }
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public void HashFilesHaveKeys()
    {
        string[] orphaned = GetRepoFiles("*.asc" + HashExtension)
            .Where(file => !File.Exists(Path.Combine(Config.RepoDirectory, file)[..^HashExtension.Length]))
            .ToArray();

        Assert.True(orphaned.Length == 0,
            $"The following hash files do not have a signing key:{Environment.NewLine}" +
            string.Join(Environment.NewLine, orphaned));
    }

    [Fact]
    public void DockerfilesDoNotDownloadKeys()
    {
        string[] offenders = Directory.GetFiles(Config.SrcDirectory, "Dockerfile", SearchOption.AllDirectories)
            .Where(dockerfile => DownloadsKey(File.ReadAllText(dockerfile)))
            .Select(ToRepoPath)
            .ToArray();

        Assert.True(offenders.Length == 0,
            "The following Dockerfiles download a signing key. Add the key to the repository instead " +
            $"(see eng/signing-keys/README.md):{Environment.NewLine}" +
            string.Join(Environment.NewLine, offenders));
    }

    [Theory]
    [InlineData("RUN curl -sLS https://packages.microsoft.com/keys/microsoft.asc | gpg --dearmor")]
    [InlineData("RUN wget -O - https://apt.kitware.com/keys/kitware-archive-latest.asc | apt-key add -")]
    [InlineData("RUN wget \\\n    https://releases.llvm.org/release-keys.asc")]
    [InlineData("RUN wget -qO- \"https://keyserver.ubuntu.com/pks/lookup?op=get&search=0x4F3E74F4\" | gpg --import")]
    [InlineData("RUN gpg --keyserver hkps://keys.openpgp.org --recv-keys 4F3E74F4")]
    [InlineData("RUN gpg --recv-keys 4F3E74F4")]
    [InlineData("RUN gpg --fetch-keys https://example.com/key")]
    [InlineData("RUN apt-key adv --keyserver keyserver.ubuntu.com --recv 4F3E74F4")]
    [InlineData("RUN rpm --import https://packages.microsoft.com/keys/microsoft.asc")]
    [InlineData("RUN rpmkeys --import \"https://example.com/RPM-GPG-KEY\"")]
    public void DetectsKeyDownload(string dockerfile)
    {
        Assert.True(DownloadsKey(dockerfile));
    }

    [Theory]
    [InlineData("COPY .signing-keys/microsoft.asc /tmp/microsoft.asc")]
    [InlineData("RUN wget -O libmd.tar.xz.asc \"https://libbsd.freedesktop.org/releases/libmd-1.2.0.tar.xz.asc\"")]
    [InlineData("RUN wget https://example.com/SHA512SUMS.txt.asc")]
    [InlineData("RUN gpgv --keyring ./signing-key.gpg archive.tar.xz.sig archive.tar.xz")]
    [InlineData("RUN rpm --import /tmp/microsoft.asc && \\\n    curl -fsSL https://example.com/archive.tar.gz -o archive.tar.gz")]
    public void DoesNotDetectKeyDownload(string dockerfile)
    {
        Assert.False(DownloadsKey(dockerfile));
    }

    // Joins continued lines first so that a command and its URL are matched together
    private static bool DownloadsKey(string dockerfile) =>
        s_lineContinuationRegex.Replace(dockerfile, " ")
            .Split('\n')
            .Any(line => s_keyDownloadRegex.IsMatch(line));

    /// <summary>
    /// Gets the repo-relative paths of the checked-in signing keys.
    /// </summary>
    internal static IEnumerable<string> GetSigningKeyPaths() => GetRepoFiles("*.asc");

    private static IEnumerable<string> GetRepoFiles(string searchPattern) =>
        Directory.GetFiles(Config.SrcDirectory, searchPattern, SearchOption.AllDirectories)
            .Concat(Directory.GetFiles(Path.Combine(Config.RepoDirectory, "eng", KeysDirectoryName), searchPattern))
            .Select(ToRepoPath)
            // Exclude the copies that eng/Stage-EngCommon.ps1 stages into Docker build contexts
            .Where(path => !path.Contains($"/{StagedKeysDirectoryName}/"))
            .Order();

    private static string ToRepoPath(string fullPath) =>
        Path.GetRelativePath(Config.RepoDirectory, fullPath).Replace('\\', '/');
}
