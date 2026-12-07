using CompanyName.MyMeetings.Modules.Registrations.Application.UserRegistrations.RegisterNewUser;
using NUnit.Framework;

namespace CompanyName.MyMeetings.Modules.Registrations.Domain.UnitTests.Passwords
{
    /// <summary>
    /// Pins the password hash format, so that hashes stored by earlier versions keep verifying.
    /// The expected hashes were produced by the original Rfc2898DeriveBytes-based implementation.
    /// </summary>
    [TestFixture]
    public class PasswordManagerTests
    {
        // From SeedDatabase.sql (password: testMemberPass).
        private const string SeedHash = "AHKrg4VuA82NvKXNoaPx0odIMnw1eRQV9IqmCHJ1jemv4sWFD3jsw6dabc1xerzgLQ==";

        private const string NonAsciiPassword = "Zażółć gęślą jaźń 🔑";

        private const string NonAsciiHash = "AM0EG5bifOrJPPJ4J0V0YpGz8V5W0rIh6V26961Ih+Qr5gI+vrw79UUrG3hDjO8UUQ==";

        [Test]
        public void VerifyHashedPassword_HashFromPreviousImplementation_IsAccepted()
        {
            Assert.That(PasswordManager.VerifyHashedPassword(SeedHash, "testMemberPass"), Is.True);
            Assert.That(PasswordManager.VerifyHashedPassword(NonAsciiHash, NonAsciiPassword), Is.True);
        }

        [Test]
        public void VerifyHashedPassword_WrongPassword_IsRejected()
        {
            Assert.That(PasswordManager.VerifyHashedPassword(SeedHash, "testMemberPass2"), Is.False);
        }

        [Test]
        public void HashPassword_ProducesVerifiableHashInTheStoredFormat()
        {
            var hash = PasswordManager.HashPassword("password");
            var bytes = Convert.FromBase64String(hash);

            Assert.That(bytes, Has.Length.EqualTo(49));
            Assert.That(bytes[0], Is.EqualTo(0));
            Assert.That(PasswordManager.VerifyHashedPassword(hash, "password"), Is.True);
            Assert.That(PasswordManager.HashPassword("password"), Is.Not.EqualTo(hash), "a random salt is expected");
        }
    }
}
