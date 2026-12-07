using System;
using System.Text.RegularExpressions;

namespace Estranged.Lfs.Data
{
    /// <summary>
    /// toxic-lfs: each repository stores its objects under its own project prefix
    /// (<c>&lt;project&gt;/&lt;oid&gt;</c>). The project name comes from the request path.
    /// </summary>
    public static class LfsProject
    {
        public const string Pattern = "^[a-z0-9][a-z0-9-]{1,62}$";

        // Same rule as Pattern, anchored with \A and \z: in .NET, "$" also matches before a trailing "\n".
        private static readonly Regex ProjectRegex = new Regex(@"\A[a-z0-9][a-z0-9-]{1,62}\z", RegexOptions.CultureInvariant);

        // git-lfs object IDs are SHA-256 hashes: 64 lowercase hex characters.
        private static readonly Regex OidRegex = new Regex(@"\A[0-9a-f]{64}\z", RegexOptions.CultureInvariant);

        public static bool IsValid(string project) => project != null && ProjectRegex.IsMatch(project);

        public static bool IsValidOid(string oid) => oid != null && OidRegex.IsMatch(oid);

        /// <summary>The storage key for an object within a project: <c>&lt;project&gt;/&lt;oid&gt;</c>.</summary>
        public static string ObjectKey(string project, string oid)
        {
            if (!IsValid(project))
            {
                throw new ArgumentException($"Invalid project name; it must match {Pattern}.", nameof(project));
            }

            if (!IsValidOid(oid))
            {
                throw new ArgumentException("Invalid object ID; it must be a SHA-256 hex string.", nameof(oid));
            }

            return $"{project}/{oid}";
        }
    }
}
