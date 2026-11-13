using Microsoft.EntityFrameworkCore;
using tm_graph_src.Controllers;
using tm_graph_src.Exceptions;

namespace tm_graph_src.Services;

public class UniquenessVerifierService(AppDbContext appDbContext, IPendingEmailQuery pendingEmails)
{
    /// <summary>
    /// Verifies that the username and email of the user are free to use.
    /// Usernames are unique through the registered users, emails through both registered users and active verifications.
    /// </summary>
    /// <exception cref="ConflictException">Thrown if an email or username is already taken.</exception>
    public async Task UserUnique(CreateUserDto userDto)
    {
        await EmailUnique(userDto.Email);
        await UserNameUnique(userDto.Username);
    }

    public async Task UserNameUnique(string username)
    {
        var usernameRegistered = await appDbContext.Users.AnyAsync(u => u.Username == username);
        if (usernameRegistered) throw new ConflictException("User with this username already exists");
    }

    public async Task EmailUnique(string email)
    {
        var emailRegistered = await appDbContext.Users.AnyAsync(u => u.Email == email);
        if (emailRegistered) throw new ConflictException("User with this email already exists");

        if (await pendingEmails.IsBeingVerified(email))
            throw new ConflictException("User with this email is already pending");
    }
}
