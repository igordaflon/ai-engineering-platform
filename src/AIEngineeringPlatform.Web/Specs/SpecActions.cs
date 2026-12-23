using System.Security.Claims;
using AIEngineeringPlatform.Agents.Specs;
using AIEngineeringPlatform.Core.Specifications;
using AIEngineeringPlatform.Web.Authentication;

namespace AIEngineeringPlatform.Web.Specs;

/// <summary>
/// As decisões das pessoas sobre uma spec. Cada ação lê a spec de novo num escopo próprio, confere que ela
/// ainda está na versão que a pessoa viu, aplica a regra do domínio, grava e atualiza o card.
/// </summary>
/// <remarks>
/// A versão vista é o que garante que ninguém assina, rejeita ou inicia algo diferente do que estava na tela:
/// se um agente ou outra pessoa mudou a spec no meio tempo, a ação é recusada e a página recarrega.
/// </remarks>
internal sealed class SpecActions(
    IServiceScopeFactory scopes,
    ApprovalPolicy policy,
    AuthenticationSettings authentication,
    SpecWorkItemNotifier notifier,
    SpecStageSignal agents,
    TimeProvider time)
{
    public Task AnswerAsync(Guid id, int version, ClaimsPrincipal user, Guid questionId, string answer) =>
        RunAsync(id, version, user, recent: false, (spec, actor) => spec.AnswerQuestion(questionId, answer, actor));

    public Task SubmitAnswersAsync(Guid id, int version, ClaimsPrincipal user) =>
        RunAsync(id, version, user, recent: false, (spec, actor) => spec.SubmitAnswers(actor));

    public Task AskQuestionAsync(Guid id, int version, ClaimsPrincipal user, string question) =>
        RunAsync(id, version, user, recent: false, (spec, actor) => spec.AskQuestion(question, actor));

    public Task EditAsync(Guid id, int version, ClaimsPrincipal user, SpecDocument document, string reason) =>
        RunAsync(id, version, user, recent: false, (spec, actor) => spec.EditDocument(document, reason, actor));

    public Task RequestClarificationAsync(Guid id, int version, ClaimsPrincipal user) =>
        RunAsync(id, version, user, recent: false, (spec, actor) => spec.RequestClarification(actor));

    /// <summary>Rebaixar dispensa assinaturas: exige login recente. Subir, não.</summary>
    public Task ChangeCriticalityAsync(Guid id, int version, ClaimsPrincipal user, Criticality criticality, string justification, bool lowering) =>
        RunAsync(id, version, user, recent: lowering, (spec, actor) => spec.ChangeCriticality(criticality, justification, actor, policy));

    public Task ApproveAsync(Guid id, int version, ClaimsPrincipal user, PlatformRole role, string comment) =>
        RunAsync(id, version, user, recent: true, (spec, actor) => spec.Approve(role, comment, actor, policy));

    public Task RejectAsync(Guid id, int version, ClaimsPrincipal user, PlatformRole role, string reason) =>
        RunAsync(id, version, user, recent: true, (spec, actor) => spec.Reject(role, reason, actor, policy));

    /// <summary>Nova tentativa de uma etapa de agente que falhou.</summary>
    public Task RetryStageAsync(Guid id, int version, ClaimsPrincipal user) =>
        RunAsync(id, version, user, recent: false, (spec, actor) => spec.Retry(actor));

    public Task DiscardAsync(Guid id, int version, ClaimsPrincipal user, string reason) =>
        RunAsync(id, version, user, recent: true, (spec, actor) => spec.Discard(reason, actor));

    /// <summary>O carimbo final: só o Tech Lead que assinou, com a revisão aprovada e íntegra.</summary>
    public Task StartAsync(Guid id, int version, ClaimsPrincipal user) =>
        RunDevelopmentAsync(id, version, user, (service, actor) => service.StartAsync(id, actor, CancellationToken.None));

    public Task RetryDevelopmentAsync(Guid id, int version, ClaimsPrincipal user) =>
        RunDevelopmentAsync(id, version, user, (service, actor) => service.RetryAsync(id, actor, CancellationToken.None));

    private async Task RunAsync(Guid id, int version, ClaimsPrincipal user, bool recent, Action<Specification, SpecActor> action)
    {
        var actor = Authorize(user, recent);
        await using var scope = scopes.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<ISpecificationRepository>();
        var specification = await LoadAsync(repository, id, version);

        var before = specification.Status;
        action(specification, actor);
        await repository.SaveChangesAsync();

        await notifier.NotifyAsync(specification, before);
        if (specification.IsAwaitingAgent)
        {
            agents.Wake();
        }
    }

    /// <summary>
    /// O início e a nova tentativa passam pelo <see cref="SpecDevelopmentService"/>, o único caminho para o
    /// desenvolvimento. A versão é conferida antes, no mesmo escopo.
    /// </summary>
    private async Task RunDevelopmentAsync(Guid id, int version, ClaimsPrincipal user, Func<SpecDevelopmentService, SpecActor, Task> action)
    {
        var actor = Authorize(user, recent: true);
        await using var scope = scopes.CreateAsyncScope();
        await LoadAsync(scope.ServiceProvider.GetRequiredService<ISpecificationRepository>(), id, version);
        await action(scope.ServiceProvider.GetRequiredService<SpecDevelopmentService>(), actor);
    }

    private SpecActor Authorize(ClaimsPrincipal user, bool recent)
    {
        var actor = user.ToActor() ?? throw new SpecificationRuleException("Sua conta não tem papel na plataforma.");
        if (recent && !RecentSignIn.IsRecent(user, authentication.RecentSignInWindow, time.GetUtcNow()))
        {
            throw new RecentSignInRequiredException(authentication.RecentSignInWindow);
        }

        return actor;
    }

    private static async Task<Specification> LoadAsync(ISpecificationRepository repository, Guid id, int version)
    {
        var specification = await repository.FindAsync(id) ?? throw new SpecificationRuleException("A spec não existe.");
        if (specification.Version != version)
        {
            throw new SpecificationConcurrencyException();
        }

        return specification;
    }
}
