using tm_graph_src;
using tm_graph_src.Services;

namespace tm_graph.Types;

public record Success<T>(T Payload);

public record Fail(VerificationFailReason Reason);

public record NoActiveAttempt;

public union VerificationResults(Success<string>, Fail, NoActiveAttempt);

public record VerificationCredentials(string Token, string Code);
public record VerificationInProcess(VerificationAttempt VerificationAttempt);

public union InitiateResult(VerificationInProcess, Success<VerificationCredentials>);

public enum VerificationFailReason
{
    WrongCredentials,
    WrongCode,
    WrongToken
}