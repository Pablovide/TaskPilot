namespace TaskPilot.Domain.Identity.Auth;

/// <summary>Port for password hashing; the domain never hashes or verifies passwords itself.</summary>
public interface IPasswordHasher
{
    string Hash(string password);

    bool Verify(string passwordHash, string password);
}
