namespace Domain.Shared.Results;

public class Error {
    public static readonly Error None = new(string.Empty, string.Empty);
    public static readonly Error NullValue = new("Error.NullValue", "The specified result value is null.");
    public static readonly Error NotFound = new("Error.NotFound", "Not found.");
    
    public Error(string message) {
        Code = string.Empty;
        Message = message;
    }

    public Error(string code, string message) {
        Code = code;
        Message = message;
    }

    public string Code { get; }
    public string Message { get; }

    public static bool operator ==(Error? a, Error? b) {
        if (a is null && b is null){ return true; }

        if (a is null || b is null){ return false; }

        return a.Equals(b);
    }

    public static bool operator !=(Error? a, Error? b) => !(a == b);

    public virtual bool Equals(Error? other) {
        if (other is null){ return false; }

        return Code == other.Code && Message == other.Message;
    }

    public override bool Equals(object? obj) => obj is Error error && Equals(error);

    public override int GetHashCode() => HashCode.Combine(Code, Message);

    public override string ToString() => string.IsNullOrEmpty(Code) ? Message : $"{Code}: {Message}";
}
