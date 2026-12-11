using FastEndpoints;

namespace MiniLipila.Modules.Auth;

public class AuthGroup : Group
{
    public AuthGroup() => Configure("auth", ep => ep.Tags("Auth"));
}

public class UsersGroup : Group
{
    public UsersGroup() => Configure("users", ep => ep.Tags("Users"));
}
