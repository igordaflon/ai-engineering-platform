using AIEngineeringPlatform.Core.Configuration;
using AIEngineeringPlatform.Core.Executions;
using AIEngineeringPlatform.Core.Integrations;

namespace AIEngineeringPlatform.Agents.Automation;

/// <summary>
/// Estado ao vivo da automação, para o painel: fila, card em andamento, cards ignorados e atividade recente.
/// Fica só em memória. O que precisa sobreviver ao processo está no banco e no Jira.
/// </summary>
public sealed class SquadAutomationStatus
{
    private const int EventLimit = 30;

    /// <summary>O que a fila de desenvolvimento contém. Não é uma coluna do Jira: só o painel inicia o desenvolvimento.</summary>
    public const string QueueLabel = "specs aprovadas e iniciadas no painel";

    private readonly Lock _lock = new();
    private readonly LinkedList<AutomationEvent> _events = new();
    private readonly Dictionary<string, SkippedWorkItem> _skipped = new(StringComparer.OrdinalIgnoreCase);
    private AutomationOptions? _options;
    private string? _notice = "Automação desligada: o painel foi aberto com o comando dashboard.";
    private DateTimeOffset? _lastPollAt;
    private string? _lastError;
    private DateTimeOffset? _lastErrorAt;
    private IReadOnlyList<QueuedWorkItem> _queue = [];
    private ActiveWorkItem? _current;

    public AutomationSnapshot Snapshot()
    {
        lock (_lock)
        {
            return new AutomationSnapshot(
                IsRunning: _options is not null,
                _notice,
                _options is null ? null : QueueLabel,
                _options?.InProgressStatus,
                _options?.FailureStatus,
                _options?.PollIntervalSeconds,
                _options?.Repositories.OrderBy(pair => pair.Key).Select(pair => new ProjectRepository(pair.Key, pair.Value)).ToList() ?? [],
                _lastPollAt,
                _lastError,
                _lastErrorAt,
                _queue,
                _current,
                _skipped.Values.OrderByDescending(item => item.At).ToList(),
                _events.ToList());
        }
    }

    internal void Disable(string reason)
    {
        lock (_lock)
        {
            _options = null;
            _notice = reason;
        }
    }

    internal void Start(AutomationOptions options)
    {
        lock (_lock)
        {
            _options = options;
            _notice = null;
            AddEvent(AutomationEventKind.Info, $"Automação iniciada. A squad desenvolve as {QueueLabel}.");
        }
    }

    internal void Stop()
    {
        lock (_lock)
        {
            _options = null;
            _notice = "Automação encerrada.";
        }
    }

    internal void RecordPoll(IReadOnlyList<WorkItem> queue)
    {
        lock (_lock)
        {
            _lastPollAt = DateTimeOffset.UtcNow;
            _queue = queue.Select(card => new QueuedWorkItem(card.Key, card.Title, card.Url)).ToList();

            // Um card ignorado que saiu da fila (alguém o moveu) não precisa mais aparecer.
            foreach (var key in _skipped.Keys.Where(key => _queue.All(card => !SameKey(card.Key, key))).ToList())
            {
                _skipped.Remove(key);
            }

            if (_lastError is not null)
            {
                _lastError = null;
                _lastErrorAt = null;
                AddEvent(AutomationEventKind.Info, "Conexão com o Jira restabelecida.");
            }
        }
    }

    /// <returns>Se o erro é novo, e não a repetição do último.</returns>
    internal bool RecordError(string message)
    {
        lock (_lock)
        {
            var isNew = _lastError != message;
            if (isNew)
            {
                AddEvent(AutomationEventKind.Failure, message);
            }

            _lastError = message;
            _lastErrorAt = DateTimeOffset.UtcNow;
            return isNew;
        }
    }

    /// <summary>Um card ignorado volta a ser tentado depois de <paramref name="retryAfter"/>, ou se sair e voltar para a fila.</summary>
    internal bool IsSkipped(string key, TimeSpan retryAfter)
    {
        lock (_lock)
        {
            return _skipped.TryGetValue(key, out var skipped) && DateTimeOffset.UtcNow - skipped.At < retryAfter;
        }
    }

    internal void Skip(WorkItem card, string reason)
    {
        lock (_lock)
        {
            _skipped[card.Key] = new SkippedWorkItem(card.Key, card.Title, card.Url, reason, DateTimeOffset.UtcNow);
            AddEvent(AutomationEventKind.Failure, $"{card.Key} não pôde ser iniciado: {reason}", card.Url);
        }
    }

    internal void Begin(WorkItem card, string repository)
    {
        lock (_lock)
        {
            _current = new ActiveWorkItem(card.Key, card.Title, card.Url, repository, DateTimeOffset.UtcNow, ExecutionId: null);
            _queue = _queue.Where(queued => !SameKey(queued.Key, card.Key)).ToList();
            AddEvent(AutomationEventKind.Info, $"{card.Key} saiu da fila: {card.Title}", card.Url);
        }
    }

    internal void RecordStep(AgentExecution step)
    {
        lock (_lock)
        {
            if (_current is { ExecutionId: null } current)
            {
                _current = current with { ExecutionId = step.ExecutionId };
            }
        }
    }

    internal void End(AutomationEventKind kind, string message, string? url = null)
    {
        lock (_lock)
        {
            _current = null;
            AddEvent(kind, message, url);
        }
    }

    private void AddEvent(AutomationEventKind kind, string message, string? url = null)
    {
        _events.AddFirst(new AutomationEvent(DateTimeOffset.UtcNow, kind, message, url));
        while (_events.Count > EventLimit)
        {
            _events.RemoveLast();
        }
    }

    private static bool SameKey(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}

/// <param name="IsRunning">A automação está consultando o Jira.</param>
/// <param name="Notice">Por que a automação não está rodando. Nulo quando está.</param>
public sealed record AutomationSnapshot(
    bool IsRunning,
    string? Notice,
    string? QueueLabel,
    string? InProgressStatus,
    string? FailureStatus,
    int? PollIntervalSeconds,
    IReadOnlyList<ProjectRepository> Projects,
    DateTimeOffset? LastPollAt,
    string? LastError,
    DateTimeOffset? LastErrorAt,
    IReadOnlyList<QueuedWorkItem> Queue,
    ActiveWorkItem? Current,
    IReadOnlyList<SkippedWorkItem> Skipped,
    IReadOnlyList<AutomationEvent> Events);

public sealed record ProjectRepository(string Project, string Repository);

public sealed record QueuedWorkItem(string Key, string Title, string Url);

/// <param name="ExecutionId">Nulo enquanto o repositório é clonado, antes da primeira etapa.</param>
public sealed record ActiveWorkItem(string Key, string Title, string Url, string Repository, DateTimeOffset StartedAt, Guid? ExecutionId);

public sealed record SkippedWorkItem(string Key, string Title, string Url, string Reason, DateTimeOffset At);

public sealed record AutomationEvent(DateTimeOffset At, AutomationEventKind Kind, string Message, string? Url);

public enum AutomationEventKind
{
    Info,
    Success,
    Failure,
}
