using tm_graph_src;
using tm_graph_src.Services;

namespace tm_graph.Types;

public record Success<T>(T Payload);

public record NoActiveAttempt;

public union VerificationResults(VerificationAttempt, NoActiveAttempt);

public record VerificationCredentials(string Token, string Code);
public record VerificationInProcess(VerificationAttempt VerificationAttempt);

public union InitiateResult(VerificationInProcess, Success<VerificationCredentials>);
