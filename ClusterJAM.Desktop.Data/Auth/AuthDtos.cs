namespace ClusterJAM.Desktop.Data.Auth;

internal sealed record LoginRequestDto(string Email, string Password);

internal sealed record PasswordRecoveryRequestDto(string Email);

internal sealed record RecoverPasswordRequestDto(string Email, string Code, string NewPassword);

internal sealed record RefreshSessionRequestDto(string RefreshToken);

internal sealed class SessionResponseDto
{
    public Guid UserId
    {
        get; set;
    }

    public string Email { get; set; } = "";

    public string AccessToken { get; set; } = "";

    public string RefreshToken { get; set; } = "";

    public double ExpiresIn
    {
        get; set;
    }

    public string TokenType { get; set; } = "";
}

internal sealed class IdentityResponseDto
{
    public Guid UserId
    {
        get; set;
    }

    public string Email { get; set; } = "";

    public string AppRole { get; set; } = "";
}

internal sealed class MessageResponseDto
{
    public string Message { get; set; } = "";
}
