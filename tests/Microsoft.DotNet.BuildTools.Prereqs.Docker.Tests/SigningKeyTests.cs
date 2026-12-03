// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Microsoft.DotNet.BuildToolsPrereqs.Docker.Tests;

/// <summary>
/// Validates the signing keys (trust anchors) that are checked in to the repository.
/// Run on demand with: ./run-tests.ps1 -OptionalArgs '--filter-class','*SigningKeyTests'
/// </summary>
public class SigningKeyTests
{
    private const string FingerprintExtension = ".fingerprint";

    // Matches a download of a key file; detached signatures of an archive (e.g. foo.tar.xz.asc) are not keys.
    private static readonly Regex s_keyDownloadRegex = new(
        @"(curl|wget)\b[^|;&]*https?://\S*(?<!\.tar\.\w+)(?<!\.tgz)(?<!\.txt)\.(asc|gpg|key|pub)\b");

    [Fact]
    public void KeysHaveFingerprintFiles()
    {
        string[] missing = GetSigningKeyPaths().Where(key => !File.Exists(ToFullPath(key) + FingerprintExtension)).ToArray();

        Assert.True(missing.Length == 0,
            $"The following signing keys do not have a {FingerprintExtension} file:{Environment.NewLine}" +
            string.Join(Environment.NewLine, missing));
    }

    [Fact]
    public void FingerprintFilesHaveKeys()
    {
        string[] orphaned = GetRepoFiles("*.asc" + FingerprintExtension)
            .Where(file => !File.Exists(ToFullPath(file)[..^FingerprintExtension.Length]))
            .ToArray();

        Assert.True(orphaned.Length == 0,
            $"The following fingerprint files do not have a signing key:{Environment.NewLine}" +
            string.Join(Environment.NewLine, orphaned));
    }

    [Fact]
    public void KeysMatchFingerprintFiles()
    {
        List<string> failures = [];

        foreach (string key in GetSigningKeyPaths())
        {
            string fingerprintFile = ToFullPath(key) + FingerprintExtension;
            if (!File.Exists(fingerprintFile))
            {
                continue; // Reported by KeysHaveFingerprintFiles
            }

            string[] expected = File.ReadAllLines(fingerprintFile)
                .Select(line => line.Trim())
                .Where(line => line.Length > 0 && !line.StartsWith('#'))
                .Select(line => line.Replace(" ", "").ToUpperInvariant())
                .Order()
                .ToArray();

            string[] actual;
            try
            {
                actual = GetPrimaryKeyFingerprints(File.ReadAllLines(ToFullPath(key))).Order().ToArray();
            }
            catch (Exception e) when (e is InvalidDataException or FormatException)
            {
                failures.Add($"{key}: {e.Message}");
                continue;
            }

            if (!expected.SequenceEqual(actual))
            {
                failures.Add($"{key}: contains [{string.Join(", ", actual)}] but its fingerprint file lists [{string.Join(", ", expected)}]");
            }
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public void DockerfilesDoNotDownloadKeys()
    {
        string[] offenders = Directory.GetFiles(Config.SrcDirectory, "Dockerfile", SearchOption.AllDirectories)
            .Where(dockerfile => File.ReadLines(dockerfile).Any(line => s_keyDownloadRegex.IsMatch(line)))
            .Select(ToRepoPath)
            .ToArray();

        Assert.True(offenders.Length == 0,
            "The following Dockerfiles download a signing key. Add the key to the repository instead " +
            $"(see eng/signing-keys/README.md):{Environment.NewLine}" +
            string.Join(Environment.NewLine, offenders));
    }

    /// <summary>
    /// Gets the repo-relative paths of the checked-in signing keys.
    /// </summary>
    internal static IEnumerable<string> GetSigningKeyPaths() => GetRepoFiles("*.asc");

    private static IEnumerable<string> GetRepoFiles(string searchPattern) =>
        Directory.GetFiles(Config.SrcDirectory, searchPattern, SearchOption.AllDirectories)
            .Concat(Directory.GetFiles(Path.Combine(Config.RepoDirectory, "eng", "signing-keys"), searchPattern))
            .Select(ToRepoPath)
            // Exclude the copies that eng/Stage-EngCommon.ps1 stages into Docker build contexts
            .Where(path => !path.StartsWith("src/") || !path.Contains("/signing-keys/"))
            .Order();

    private static string ToRepoPath(string fullPath) =>
        Path.GetRelativePath(Config.RepoDirectory, fullPath).Replace('\\', '/');

    private static string ToFullPath(string repoPath) =>
        Path.Combine(Config.RepoDirectory, repoPath);

    /// <summary>
    /// Computes the fingerprints of the primary keys in an ASCII-armored OpenPGP public key file (RFC 4880).
    /// </summary>
    private static List<string> GetPrimaryKeyFingerprints(string[] armoredLines)
    {
        const int PublicKeyTag = 6;
        List<string> fingerprints = [];

        foreach (byte[] block in ReadArmoredBlocks(armoredLines))
        {
            int offset = 0;
            while (offset < block.Length)
            {
                (int tag, int length) = ReadPacketHeader(block, ref offset);
                if (length > block.Length - offset)
                {
                    throw new InvalidDataException("Truncated OpenPGP packet.");
                }

                if (tag == PublicKeyTag)
                {
                    ReadOnlySpan<byte> body = block.AsSpan(offset, length);
                    if (body.Length == 0 || body[0] != 4)
                    {
                        throw new InvalidDataException("Only version 4 OpenPGP keys are supported.");
                    }

                    // A v4 fingerprint is the SHA-1 of 0x99, the two-octet body length, and the body.
                    byte[] hashInput = new byte[body.Length + 3];
                    hashInput[0] = 0x99;
                    BinaryPrimitives.WriteUInt16BigEndian(hashInput.AsSpan(1), checked((ushort)body.Length));
                    body.CopyTo(hashInput.AsSpan(3));
                    fingerprints.Add(Convert.ToHexString(SHA1.HashData(hashInput)));
                }

                offset += length;
            }
        }

        if (fingerprints.Count == 0)
        {
            throw new InvalidDataException("No OpenPGP public key was found.");
        }

        return fingerprints;
    }

    private static IEnumerable<byte[]> ReadArmoredBlocks(string[] lines)
    {
        System.Text.StringBuilder? base64 = null;
        bool inHeaders = false;

        foreach (string rawLine in lines)
        {
            string line = rawLine.Trim();
            if (line == "-----BEGIN PGP PUBLIC KEY BLOCK-----")
            {
                base64 = new();
                inHeaders = true;
            }
            else if (line == "-----END PGP PUBLIC KEY BLOCK-----" && base64 is not null)
            {
                yield return Convert.FromBase64String(base64.ToString());
                base64 = null;
            }
            else if (base64 is not null)
            {
                if (inHeaders)
                {
                    // Armor headers ("Key: Value") end at the first blank line
                    inHeaders = line.Length > 0;
                }
                else if (!line.StartsWith('='))
                {
                    // Lines starting with '=' are the CRC-24 checksum
                    base64.Append(line);
                }
            }
        }

        if (base64 is not null)
        {
            throw new InvalidDataException("Unterminated OpenPGP armor block.");
        }
    }

    private static (int Tag, int Length) ReadPacketHeader(byte[] data, ref int offset)
    {
        try
        {
            byte header = data[offset++];
            if ((header & 0x80) == 0)
            {
                throw new InvalidDataException("Invalid OpenPGP packet header.");
            }

            if ((header & 0x40) != 0)
            {
                // New packet format
                int tag = header & 0x3F;
                int first = data[offset++];
                if (first < 192)
                {
                    return (tag, first);
                }

                if (first < 224)
                {
                    return (tag, ((first - 192) << 8) + data[offset++] + 192);
                }

                if (first == 255)
                {
                    int length = checked((int)BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(offset, 4)));
                    offset += 4;
                    return (tag, length);
                }

                throw new InvalidDataException("Partial body lengths are not supported.");
            }
            else
            {
                // Old packet format
                int tag = (header >> 2) & 0x0F;
                int lengthSize = (header & 0x03) switch
                {
                    0 => 1,
                    1 => 2,
                    2 => 4,
                    _ => throw new InvalidDataException("Indeterminate packet lengths are not supported."),
                };

                ReadOnlySpan<byte> lengthBytes = data.AsSpan(offset, lengthSize);
                offset += lengthSize;
                int length = lengthSize switch
                {
                    1 => lengthBytes[0],
                    2 => BinaryPrimitives.ReadUInt16BigEndian(lengthBytes),
                    _ => checked((int)BinaryPrimitives.ReadUInt32BigEndian(lengthBytes)),
                };

                return (tag, length);
            }
        }
        catch (Exception e) when (e is IndexOutOfRangeException or ArgumentOutOfRangeException or OverflowException)
        {
            throw new InvalidDataException("Truncated OpenPGP packet.", e);
        }
    }
}
