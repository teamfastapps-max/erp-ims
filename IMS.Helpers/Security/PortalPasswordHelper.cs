using System;
using System.Security.Cryptography;

namespace IMS.Helpers.Security
{
    /// <summary>
    /// Shared cryptographically random password generator and PBKDF2-SHA256 hasher/verifier
    /// used across student enrollment and Student Portal authentication.
    /// </summary>
    public static class PortalPasswordHelper
    {
        private const string Upper = "ABCDEFGHJKLMNPQRSTUVWXYZ";
        private const string Lower = "abcdefghjkmnpqrstuvwxyz";
        private const string Digits = "23456789";
        private const string Specials = "@#$%!*";
        private const string All = Upper + Lower + Digits + Specials;

        /// <summary>
        /// Generates a readable, cryptographically random initial portal password.
        /// Guarantees at least one uppercase letter, lowercase letter, digit, and symbol.
        /// </summary>
        public static string GenerateRandomPassword(int length = 10)
        {
            if (length < 8) length = 8;

            Span<char> chars = stackalloc char[length];
            chars[0] = Upper[RandomNumberGenerator.GetInt32(Upper.Length)];
            chars[1] = Lower[RandomNumberGenerator.GetInt32(Lower.Length)];
            chars[2] = Digits[RandomNumberGenerator.GetInt32(Digits.Length)];
            chars[3] = Specials[RandomNumberGenerator.GetInt32(Specials.Length)];

            for (int i = 4; i < length; i++)
                chars[i] = All[RandomNumberGenerator.GetInt32(All.Length)];

            // Fisher-Yates shuffle with CSPRNG
            for (int i = length - 1; i > 0; i--)
            {
                int j = RandomNumberGenerator.GetInt32(i + 1);
                (chars[i], chars[j]) = (chars[j], chars[i]);
            }

            return new string(chars);
        }

        /// <summary>
        /// Hashes a plaintext password using PBKDF2-SHA256 ("saltBase64:hashBase64").
        /// </summary>
        public static string HashPassword(string password)
        {
            if (string.IsNullOrEmpty(password))
                throw new ArgumentException("Password cannot be empty.", nameof(password));

            byte[] salt = RandomNumberGenerator.GetBytes(16);
            using var pbkdf2 = new Rfc2898DeriveBytes(password, salt, 10000, HashAlgorithmName.SHA256);
            byte[] hash = pbkdf2.GetBytes(32);
            return $"{Convert.ToBase64String(salt)}:{Convert.ToBase64String(hash)}";
        }

        /// <summary>
        /// Verifies an entered plaintext password against a stored PBKDF2-SHA256 hash
        /// (with legacy plaintext fallback if no salt separator exists).
        /// </summary>
        public static bool VerifyPassword(string enteredPassword, string? storedHash)
        {
            if (string.IsNullOrEmpty(enteredPassword) || string.IsNullOrEmpty(storedHash))
                return false;

            if (!storedHash.Contains(':'))
                return string.Equals(enteredPassword, storedHash, StringComparison.Ordinal);

            var parts = storedHash.Split(':');
            if (parts.Length != 2) return false;

            try
            {
                byte[] salt = Convert.FromBase64String(parts[0]);
                byte[] storedSubkey = Convert.FromBase64String(parts[1]);

                using var pbkdf2 = new Rfc2898DeriveBytes(enteredPassword, salt, 10000, HashAlgorithmName.SHA256);
                byte[] generatedSubkey = pbkdf2.GetBytes(32);

                return CryptographicOperations.FixedTimeEquals(storedSubkey, generatedSubkey);
            }
            catch (FormatException)
            {
                return false;
            }
        }
    }
}
