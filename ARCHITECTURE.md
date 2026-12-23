# Arquitetura

## Visão geral

```
Web ──► Agents ──────────► Core
 │  └─► Infrastructure ──► Core
Cli ──► (os mesmos dois)
```

`Agents` e `Infrastructure` não se referenciam. Eles se encontram na injeção de dependência, por meio do `IChatClient` (a abstração da Microsoft para modelos de chat) e dos contratos do `Core`. É isso que permite trocar o provedor de IA sem tocar nos agentes.

| Projeto | Responsabilidade | Não contém |
|---|---|---|
| `Core` | O domínio da spec (revisões, perguntas, quality, assinaturas, auditoria e a política de aprovação), o ciclo de vida das execuções, os contratos dos agentes e de configuração | Qualquer pacote externo |
| `Agents` | Os agentes da spec e do desenvolvimento, as instruções, os workflows, o `SpecificationService`, o `SpecDevelopmentService`, o `FeatureDeliveryService` e os workers da automação | Referência a provedor ou banco |
| `Infrastructure` | Provedores de IA, git, comandos, Jira, GitHub, EF Core e SQLite | Referência a agentes ou workflow |
| `Web` | O painel em Blazor, o login, as ações das pessoas sobre a spec e o host dos workers | Regras do domínio: toda decisão passa pelo agregado `Specification` |
| `Cli` | Consulta do histórico e simulação | Qualquer caminho para execução real |

## Fluxo de execução

1. O `DevelopmentWorker` chama `FeatureDeliveryService.RunAsync` com uma spec iniciada no painel (`FeatureDeliveryRequest.FromApprovedSpecification`). Na simulação, a CLI chama o mesmo serviço só com a demanda.
2. O serviço cria e persiste uma `Execution`. O ID dela correlaciona todos os registros e logs.
3. Com repositório:
   - o `IWorkspaceManager` clona o repositório numa pasta própria e cria a branch da execução;
   - o `IProjectContextLoader` lê, na cópia, a constitution, o perfil de stack e os comandos, que entram no contexto como `project`;
   - o serviço monta as `WorkspaceTools` da execução.
4. O workflow é montado com `WorkflowBuilder` e executado pelo `InProcessExecution` do Agent Framework.
5. Em cada etapa de agente, um `AgentStepExecutor<TResult>`:
   - serializa o contexto em JSON e emite `AgentStepStartedEvent`;
   - chama o agente com `RunAsync<TResult>` e as ferramentas da etapa, e emite `AgentRespondedEvent`;
   - valida a resposta e devolve o contexto acrescido do resultado.
   Na etapa de verificação, o `VerificationExecutor` executa build e testes, sem modelo.
6. O serviço observa os eventos, persiste cada mudança de estado e avisa quem chamou: o estado ao vivo do worker ou a saída da CLI.
7. O workflow termina com a revisão: a primeira, ou a final, quando houve rodada de correção.
8. Com repositório e execução concluída, o serviço grava a spec aprovada em `specs/<card>.md` e faz o commit das alterações na branch.
9. Com uma spec e um commit, o serviço envia a branch, abre o PR e move o card. Isso é registrado como a etapa `Publication`.

Com uma spec, a primeira etapa é o `SpecificationExecutor`, da plataforma: ele converte a spec assinada no `RequirementsResult` que as etapas seguintes esperam, com os mesmos IDs. O Requirements Agent só roda na simulação.

Uma falha encerra o workflow. A etapa e a execução ficam com status `Failed` e a mensagem de erro, e o que já havia sido concluído permanece salvo. Não há commit, mas a cópia de trabalho continua disponível para inspeção.

## Integração com o Microsoft Agent Framework

| Recurso do framework | Uso |
|---|---|
| `ChatClientAgent` e `ChatClientAgentOptions` | Criação dos agentes |
| `RunAsync<T>` | Saída estruturada e tipada |
| `Executor<TIn, TOut>` e `WorkflowBuilder` | Etapas e ordem de execução |
| `AddEdge<T>` com condição | Rodada de correção, só quando a revisão pede ajustes |
| `ChatClientAgentRunOptions` | Ferramentas por execução, ligadas à cópia de trabalho |
| `FunctionInvokingChatClient` | Loop de ferramentas, com até 80 idas e voltas por etapa |
| `WorkflowEvent` | Progresso, persistência e falhas |

Não há motor de workflow próprio: a plataforma define as etapas, e o framework as coordena.

## Agentes

Cada agente tem uma pasta com dois arquivos: `*Agent.cs`, que o compõe, e `*Instructions.cs`, com as instruções em pt-BR. Eles são registrados como singletons, com o ID do agente como chave.

As instruções descrevem só o papel do agente e não citam linguagem ou framework. `AgentInstructions.Compose` acrescenta a todas o mesmo trecho sobre o contexto do projeto, com a precedência constitution > perfil de stack > instruções base.

## Contexto do projeto

| Fonte | Local | Mantida por |
|---|---|---|
| Constitution | `.squad/constitution.md` ou `CONSTITUTION.md` no repositório alvo | Time do projeto |
| Perfil de stack | `profiles/<stack>.md`, copiado para a pasta do executável | Plataforma |

O `ProjectContextLoader` (Infrastructure) lê a constitution e procura `stack:` no cabeçalho (front matter). Sem essa linha, deduz a stack pelos arquivos da raiz e do primeiro nível de pastas. Um perfil declarado que não existe é erro. Um perfil deduzido que não existe é apenas ignorado.

O conteúdo entra inteiro no contexto, logo após a demanda. Fica na parte estável do prompt, igual em todas as etapas. Cada arquivo tem limite de 200 KB, e um arquivo maior falha em vez de ser cortado.

O cabeçalho do perfil também declara os comandos `build`, `test`, `lint` e `format`. A constitution pode substituir cada um. Outras chaves do cabeçalho nunca viram comando.

## Cópia de trabalho e ferramentas

| Peça | Projeto | Responsabilidade |
|---|---|---|
| `IWorkspaceManager` / `GitWorkspaceManager` | Core / Infrastructure | Clone, branch, lista de alterações, diff e commit, com o `git` da máquina |
| `ICommandRunner` / `ShellCommandRunner` | Core / Infrastructure | Executa um comando declarado no shell do sistema, com tempo limite e saída limitada |
| `WorkspaceTools` | Agents | As ferramentas dos agentes, como `AIFunction` |
| `VerificationExecutor` | Agents | Etapa do workflow que roda build e testes, sem modelo |

Cada execução clona o repositório em `Squad:WorkspacesPath`, numa pasta nova. O repositório de origem nunca é alterado. A branch se chama `squad/<resumo-da-demanda>-<8 caracteres do id>`.

Regras das ferramentas:

- Todo caminho é resolvido a partir da raiz da cópia. Um caminho que sai dela é recusado.
- `.git` não pode ser lido nem alterado. `.squad` pode ser lido, mas não alterado, porque a squad não muda as regras do próprio projeto.
- `run_command` recebe só o nome de um comando declarado. O agente nunca escreve a linha de comando.
- Erros esperados, como arquivo inexistente ou trecho não encontrado, voltam como texto, para o agente corrigir o pedido.
- `write_file` e `edit_file` mantêm o fim de linha (CRLF ou LF) e o BOM do arquivo existente, para o diff mostrar só o que mudou.

O commit nunca inclui `bin/`, `obj/`, `node_modules/` e `TestResults/`, mesmo que o repositório não tenha `.gitignore` para eles, porque a verificação compila dentro da cópia.

A verificação é feita pela plataforma, e não por um agente, porque o revisor precisa do estado real do código, e não da declaração de quem o escreveu. Um build ou teste falhando não interrompe o workflow: vira um achado Critical na revisão, o que leva à rodada de correção.

| Decisão | Alternativa considerada | Motivo |
|---|---|---|
| Agentes agnósticos e perfil de stack | Um workflow ou agente por stack | Os papéis não mudam entre stacks; o conhecimento e as ferramentas, sim. Evita multiplicar prompts por stack e funciona em monorepos |
| Constitution no repositório alvo | Constitution nesta plataforma | Ela evolui junto com o código que descreve, e cada time é dono da sua |
| Clone local por execução | Alterar o repositório informado | Isola execuções simultâneas e nunca deixa o repositório do usuário num estado intermediário |
| Comandos declarados, escolhidos pelo nome | Shell livre para o agente | Limita o que um modelo pode executar na máquina ao que o time do projeto e a plataforma declararam |
| Verificação pela plataforma | Confiar no relato do Developer e do QA | O revisor decide com base no resultado real de build e testes |
| Uma rodada de correção | Repetir até aprovar | Custo e duração previsíveis. Depois dela, a decisão é humana |

As instruções determinam que a demanda e os resultados anteriores sejam tratados como dados. Isso reduz, mas não elimina, o risco de injeção de prompt quando houver modelos reais.

As ferramentas não ficam na definição dos agentes, que são singletons. Elas dependem da cópia de trabalho de cada execução, então o workflow as passa a cada chamada, em `ChatClientAgentRunOptions`. O conjunto de cada etapa está em `SoftwareFeatureDeliveryWorkflow.Build`.

Num loop com ferramentas, o agente pode escrever comentários entre as chamadas, e o `AgentResponse.Text` junta o texto de todas as mensagens. Por isso, o `AgentStepExecutor` lê o resultado da última mensagem do assistente. Se essa mensagem ainda for uma chamada de ferramenta, o agente atingiu o limite de iterações, e a etapa falha com essa mensagem.

**Para adicionar um agente:** crie o ID em `AgentIds`, o contrato de saída e o campo correspondente em `FeatureDeliveryContext`, a pasta do agente, o registro em `AddSoftwareFeatureDelivery` e a etapa no workflow. Inclua também a simulação no DemoProvider e a apresentação na CLI.

## Jira e GitHub

| Peça | Projeto | Responsabilidade |
|---|---|---|
| `IWorkItemTracker` / `JiraWorkItemTracker` | Core / Infrastructure | Lê o card, confere e faz a transição, e comenta. Jira Cloud, API REST v3, e-mail e token (Basic) |
| `AdfConverter` e `AcceptanceCriteriaParser` | Infrastructure | Convertem a descrição (Atlassian Document Format) em Markdown e encontram os critérios de aceite |
| `IPullRequestPublisher` / `GitHubPullRequestPublisher` | Core / Infrastructure | Identifica o repositório, envia a branch com o `git` da máquina e abre o PR pela API REST |
| `PullRequestDescription` | Agents | Título e descrição do PR, a partir do contexto final |

O card é lido uma vez, quando a spec é criada, e guardado nela. O desenvolvimento não lê o card de novo: `FeatureDeliveryRequest.FromApprovedSpecification` monta a demanda a partir da revisão assinada, com os critérios de aceite da spec em `FeatureDeliveryContext.AcceptanceCriteria` e o documento em `ApprovedSpec`.

Com `OpenPullRequest`, o que só acontece com uma spec, o serviço faz um pré-voo antes de clonar: token e acesso ao repositório (`GET /repos/{dono}/{nome}`) e, com card, a existência de uma transição para `Jira:ReviewStatus`. A transição é procurada pelo nome do status de destino ou da própria transição, sem diferenciar maiúsculas e acentos. Se o card já estiver no status, nada é feito.

Depois do commit, a etapa `Publication`:

1. envia a branch para `https://github.com/{dono}/{nome}.git`. O token vai num cabeçalho `http.extraheader`, passado por `GIT_CONFIG_*`. Ele não aparece nos argumentos do processo, na URL do remote nem na cópia de trabalho. O gerenciador de credenciais fica desligado, para que um token inválido falhe em vez de abrir uma janela;
2. abre o PR contra a branch de origem da cópia, como rascunho se o parecer final for `ChangesRequired`. Se o repositório não aceitar rascunho (alguns planos, em repositórios privados), o PR é aberto normalmente, com "[Requer ajustes]" no título;
3. move o card e comenta com o link do PR e o consumo da execução (`UsageReport`). O comentário é complementar: se falhar, só gera um aviso no log.

Uma falha no push, no PR ou na transição encerra a execução como `Failed`. O commit continua na cópia de trabalho, e um PR já aberto fica registrado em `Executions.PullRequestUrl`.

| Decisão | Alternativa considerada | Motivo |
|---|---|---|
| Push e PR feitos pela plataforma | Ferramenta de PR para um agente | O que sai da máquina não depende de um modelo. Nenhum agente recebe credencial |
| Pré-voo antes da squad | Descobrir o erro no final | Uma execução com modelos reais custa minutos e tokens; um token errado custa segundos |
| Critérios lidos da descrição | Campo personalizado do Jira | Funciona em qualquer projeto, sem configurar campo. Um campo pode ser lido depois, no mesmo `WorkItem` |
| `HttpClient` próprio em cada integração | `IHttpClientFactory` | Duas integrações, com um cliente cada, que vive tanto quanto o processo. Evita uma dependência a mais |
| Só Jira Cloud e github.com | Data Center e GitHub Enterprise | É o ambiente do MVP. O endereço da API e o tipo de autenticação são os pontos a abrir |

## Spec e assinaturas

O domínio fica em `Core/Specifications`, sem dependências externas. O agregado `Specification` é o único lugar que decide o que pode acontecer com uma spec. Painel, workers e agentes só chamam os métodos dele, que conferem status, papel e regras e registram o evento de auditoria na mesma operação.

| Peça | Responsabilidade |
|---|---|
| `Specification` | Status, revisões, perguntas, relatórios do quality, assinaturas, criticidade e a ligação com a execução |
| `SpecRevision` | Conteúdo imutável de uma revisão, com autor, motivo e hash SHA-256 |
| `SpecApproval` | Assinatura de um papel numa revisão. Só pode ser invalidada, com motivo |
| `SpecAuditEvent` | Evento numerado: quem, quando, revisão e detalhes |
| `ApprovalPolicy` | Papéis exigidos por criticidade e limite de rodadas do quality (seção `Approval`), validados na inicialização |
| `SpecQualityRules` | As verificações determinísticas do quality |
| `SpecMarkdown` | O `specs/<card>.md` que vai no commit e o trecho do PR |

Garantias:

- **Hash:** cada revisão guarda o hash do conteúdo, recalculado ao ler (`HasIntegrity`). A aprovação grava o hash da revisão assinada, e o início e a nova tentativa conferem os dois antes de enfileirar. O `DevelopmentWorker` confere de novo antes de executar.
- **Separação de funções:** uma pessoa assina uma vez por revisão, e cada papel exigido precisa de uma pessoa diferente. Só um Tech Lead que assinou inicia. O ator `system` (os agentes) não assina, não rejeita e não inicia.
- **Criticidade:** um agente só sobe a criticidade. Rebaixar exige o papel mais alto que deixaria de ser exigido, e as assinaturas dos papéis que saem continuam registradas.
- **Política:** `Approval:RequiredRoles` precisa exigir o Tech Lead em todo nível, e cada nível precisa incluir os papéis do nível abaixo, para que subir a criticidade nunca dispense ninguém. Uma política inválida impede a inicialização.
- **Concorrência:** `Specification.Version` é um token de concorrência do EF Core. Duas gravações sobre a mesma versão não passam: a segunda recebe `SpecificationConcurrencyException`.
- **Auditoria no banco:** triggers do SQLite recusam `UPDATE` e `DELETE` em `SpecAuditEvents` e `SpecRevisions`, `DELETE` em `SpecApprovals` e qualquer `UPDATE` em `SpecApprovals` que não seja a invalidação.

O `SpecificationService` (Agents) executa uma etapa por vez para uma spec que espera um agente: rascunho, clarify ou quality. Os agentes `SpecWriter` e `SpecClarifier` recebem as ferramentas de leitura numa cópia nova do repositório, na branch `spec/<card>-<id>-r<n>`. O `SpecQuality` não recebe ferramentas. A gravação do resultado usa a versão lida antes da chamada: se uma pessoa mudou a spec no meio, o resultado é descartado. A esteira está em [workflows/specification.md](workflows/specification.md).

## Painel e login

O painel (`Web`) é Blazor com renderização interativa no servidor e componentes do Fluent UI Blazor. Ele também hospeda os workers, então um processo só cuida do painel e da automação.

| Peça | Responsabilidade |
|---|---|
| `PlatformAuthentication` | Login pelo Entra ID (Microsoft.Identity.Web) ou pelos usuários fictícios, cookie, políticas e os endpoints `/auth/*` |
| `RecentSignIn` | O claim `aiep_auth_time` e a regra de login recente |
| `LoopbackGuard` | No modo de desenvolvimento, recusa a subida fora de `localhost` e responde 403 a outro endereço |
| `OverviewReader` e `DashboardQuery` | Indicadores, séries, execuções e detalhe da visão geral |
| `SpecReader` | Lista e detalhe das specs, com os papéis que faltam |
| `SpecActions` | Toda ação de pessoa sobre uma spec |
| `SpecText` e `LineDiff` | O formato de texto da edição e a comparação entre revisões |

Um circuito do Blazor vive enquanto a aba está aberta, e um `DbContext` não pode viver tanto. Por isso, `OverviewReader`, `SpecReader` e `SpecActions` são singletons que abrem um escopo por consulta ou ação.

Cada ação do `SpecActions` recebe o id da spec, a versão que a pessoa estava vendo e o `ClaimsPrincipal`, e segue sempre a mesma ordem:

1. monta o ator a partir dos claims: o id é o `oid` do Entra ID, e os papéis vêm do claim `roles`;
2. para assinar, rejeitar, iniciar, tentar de novo, descartar ou rebaixar a criticidade, confere o login recente;
3. carrega a spec e recusa a ação se a versão não for a vista pela pessoa;
4. chama o método do agregado, grava, comenta e move o card e acorda o worker se a spec voltou a esperar um agente.

O login recente usa o `auth_time` do token de ID, quando o tenant o envia. Sem ele, só conta uma reautenticação pedida pelo painel (`/auth/reauth`, com `prompt=login` e `max_age=0`). O login dura `Authentication:SessionHours`, com renovação por uso. O cookie é `HttpOnly`, `SameSite=Lax` e, fora do Development, `Secure`. O logout é um `POST` com antiforgery. `returnUrl` só aceita caminhos locais.

No modo de desenvolvimento, `/login` lista seis usuários fictícios, com ids `dev-*`. Esse modo se recusa a subir fora do ambiente Development ou num endereço que não seja de loopback. A configuração do Entra ID está em [docs/entra-id.md](docs/entra-id.md).

## Workers

| Peça | Projeto | Responsabilidade |
|---|---|---|
| `AutomationOptions` | Core | Colunas do Jira, intervalo e repositório por projeto (seção `Automation`) |
| `SpecWorker` | Agents | Busca os cards em `SpecRequestStatus`, cria as specs e executa as etapas de agente pendentes |
| `DevelopmentWorker` | Agents | Executa as specs iniciadas, uma por vez, e trata o desfecho |
| `SpecWorkItemNotifier` | Agents | Move e comenta o card a cada mudança de status da spec |
| `SpecStageSignal` e `DevelopmentSignal` | Agents | Acordam o worker na hora em que o painel muda uma spec, sem esperar o intervalo |
| `SquadAutomationStatus` | Agents | Estado ao vivo, em memória, para a visão geral |
| `IWorkItemTracker.SearchByStatusAsync` e `MoveToAsync` | Core / Infrastructure | Busca por JQL (`POST /rest/api/3/search/jql`, `ORDER BY Rank`) e transição para qualquer status |

A fila do desenvolvimento é o banco: specs em `InDevelopment` sem execução ligada, na ordem em que foram iniciadas. O worker liga a execução à spec assim que ela começa, o que impede que a mesma spec rode duas vezes. Um desfecho sem PR move o card para `FailureStatus`, e um Tech Lead que assinou pode tentar de novo pelo painel. A nova tentativa confere o hash de novo.

As atualizações do desfecho usam um prazo próprio de 60 segundos, e não o token de encerramento, para que o card seja atualizado mesmo durante o Ctrl+C. O `ShutdownTimeout` do host é de 90 segundos por isso.

A visão geral lê o banco a cada 4 segundos, e o banco usa WAL para que essas leituras não esperem as gravações da execução. Uma execução em andamento sem atividade há mais de 2 horas é marcada como provavelmente interrompida, sem alterar o banco.

`Web:EnableAutomation` desliga os dois workers. O painel continua funcionando, e as ações nele ficam gravadas e esperam a automação voltar.

| Decisão | Alternativa considerada | Motivo |
|---|---|---|
| Spec assinada antes do desenvolvimento | Coluna do Jira dispara a squad | Ninguém gasta uma execução nem abre um PR sobre algo que não foi esclarecido, revisado e aceito por quem responde por ele |
| Política por criticidade | Mesmas assinaturas para tudo | Uma mudança pequena não espera Arquitetura e Segurança. Uma sensível não passa sem elas |
| Agente só sobe a criticidade | Agente decide a criticidade | Um modelo, ou um texto injetado no card, não consegue dispensar uma assinatura |
| Assinatura presa ao hash da revisão | Assinatura presa à spec | Qualquer mudança depois da assinatura exige assinar de novo, e o desenvolvimento recebe exatamente o que foi assinado |
| Auditoria com triggers no banco | Só a regra no código | Um erro no código ou uma gravação direta pelo EF Core não apagam o histórico |
| Login recente para assinar e iniciar | Só o login da sessão | Uma sessão esquecida aberta não assina por ninguém |
| Respostas e assinaturas no painel | Comentários no Jira | O Jira não identifica o papel de quem comenta, e um comentário pode ser editado depois |
| Blazor no servidor e Fluent UI | Página estática e API | O estado fica no servidor, sem token no navegador e sem build de front-end. Os componentes seguem o padrão visual da Microsoft |
| Workers no processo do painel | Serviço separado | Uma implantação só. Os workers não dependem do painel e podem ser movidos depois |
| Consulta periódica ao Jira | Webhook do Jira ou Automation for Jira | Funciona numa máquina sem endereço público e sem configurar nada no Jira além das colunas. Um webhook pode disparar a mesma rotina depois |
| Um desenvolvimento por vez | Execuções em paralelo | Custo e uso da máquina previsíveis, e build e testes do repositório sem concorrência |
| Indicadores só com dados registrados | Estimar horas economizadas | Cada número pode ser conferido no histórico. O custo é a única estimativa, pela tabela de preços |

## Provedores de IA

`IAiProvider` é a única abstração própria sobre IA. Ela informa o nome do provedor, se ele é simulado, e cria um `IChatClient` para um agente e modelo. Mensagens, streaming e ferramentas continuam nas abstrações oficiais.

O `AgentProviderResolver` lê a configuração, valida tudo na inicialização e resolve o provedor de cada agente. O provedor e o modelo gravados no histórico vêm dele, e não dos metadados do cliente: o cliente do Foundry, por exemplo, se identifica como `openai`.

Cada provedor define o seu modelo padrão (`IAiProvider.DefaultModel`), usado quando o agente não configura `Model`. O modelo gravado no histórico é sempre o efetivo.

### AnthropicProvider

O Claude é acessado pelo SDK oficial da Anthropic (pacote `Anthropic`), cujo `AsIChatClient` já entrega um `IChatClient`. Não há adaptador próprio. Um único `AnthropicClient` atende todos os agentes. Ele é criado só quando algum agente usa o provedor, então uma execução 100% Demo não exige credenciais.

- **Credenciais:** `AI:Anthropic:ApiKey` (User Secrets ou variável de ambiente). Vazia, o SDK procura `ANTHROPIC_API_KEY` e o login do `ant auth login`.
- **Modelo padrão:** `claude-haiku-5-5` no `appsettings.json` do MVP, pelo custo. O padrão do código é `claude-opus-5-5`.
- **Prompt caching:** o `PromptCachingChatClient` envia `cache_control` no nível do request em toda chamada. No loop de ferramentas, cada volta reenvia a conversa inteira, e o prefixo já visto sai a cerca de 10% do preço de entrada.
- **Recusas:** se um classificador de segurança recusar a chamada, o `BetaRefusalFallbackHandler` do SDK repete a chamada em `AI:Anthropic:RefusalFallbackModel`.
- **Saída estruturada:** o `AgentStepExecutor` envia o JSON Schema do contrato, com as referências internas expandidas (`StructuredOutput`), porque a API só aceita `$ref` sob `$defs`. A validação estrita da resposta continua no `AgentStepExecutor`.

### DemoProvider

O `DemoChatClient` é um `IChatClient` como qualquer outro. Ele lê o contexto da mensagem recebida, então uma quebra na passagem de contexto causa falha em vez de passar despercebida. As respostas são determinísticas, e os achados da revisão resultam de verificações sobre as etapas anteriores.

`IsSimulated` é declarado pelo provedor. Um modelo não tem como afirmar, pela própria resposta, que é real ou simulado.

### Como adicionar o Microsoft Foundry

1. Adicione a `Infrastructure` os pacotes `Azure.AI.Projects`, `Azure.Identity` e `Microsoft.Extensions.AI.OpenAI`.
2. Crie um `FoundryProvider : IAiProvider` que mantenha um único `AIProjectClient` e devolva um cliente por modelo:

   ```csharp
   projectClient.GetProjectOpenAIClient().GetChatClient(model).AsIChatClient()
   ```

3. Registre-o em `AddAiProviders` e crie a seção de configuração com o endpoint.
4. Altere `Provider` e `Model` dos agentes desejados. É possível migrar um agente por vez.

Esse caminho usa inferência direta: instruções e orquestração continuam nesta plataforma, sem agentes gerenciados no Foundry. Ele foi compilado com `Azure.AI.Projects` 3.1.0, mas ainda não foi executado contra o serviço.

Em dezembro de 2026, a Responses API é o ponto de partida recomendado na documentação, mas o SDK .NET ainda a marca como experimental. Por isso a sugestão é começar por Chat Completions. O pacote `Microsoft.Agents.AI.Foundry` não é necessário, e suas versões atuais são preview.

### Como adicionar o MuleSoft AI Gateway

O gateway expõe endpoints no formato OpenAI, como `/chat/completions`. O provedor deve usar o `OpenAIClient` com o endereço do gateway em `OpenAIClientOptions.Endpoint` e enviar os cabeçalhos `client_id` e `client_secret` por uma política do pipeline HTTP.

Confirme com a equipe do gateway se `response_format` com JSON Schema está habilitado, pois os agentes dependem de saída estruturada. A [documentação da MuleSoft](https://docs.mulesoft.com/agent-fabric/model-proxy-request) o descreve para `/chat/completions`.

## Persistência e rastreabilidade

| Tabela | Conteúdo |
|---|---|
| `Executions` | Demanda, workflow, status, erro e datas |
| `AgentExecutions` | Ordem, etapa, provedor, modelo, simulação, status, entrada, saída, erro, datas e consumo |
| `Specifications` | Card lido, repositório, status, criticidade, hash aprovado, quem iniciou, execução ligada e versão |
| `SpecRevisions`, `SpecQuestions`, `SpecQualityReports`, `SpecApprovals`, `SpecAuditEvents` | Revisões, perguntas e respostas, relatórios do quality, assinaturas e auditoria de cada spec |

`Executions` também guarda o repositório, a branch, a pasta da cópia de trabalho e o commit, além do card (`WorkItemKey`), do PR (`PullRequestUrl`, `PullRequestIsDraft`) e da spec que a originou (`SpecificationId`, `SpecContentHash`, o hash da revisão executada). As etapas dos agentes da spec ficam em execuções do workflow `Specification`, uma por chamada. A coluna `AgentId` de `AgentExecutions` guarda o id da etapa (`StepIds`): o Developer aparece como `Developer` e, na correção, como `Developer.Correction`. A verificação aparece como `Verification`, com o provedor "Plataforma".

- **Entrada e saída** são o JSON exato trocado com o agente. A resposta é registrada antes da validação, portanto uma resposta fora do contrato também pode ser consultada.
- **Consumo** nulo significa "não informado". `InputTokens` inclui as leituras e gravações de cache, registradas também em `CacheReadTokens` e `CacheWriteTokens`.
- **Custo estimado** (`EstimatedCost`, US$): o `UsageCostChatClient` calcula o custo de cada chamada ao Claude pela tabela `AI:Anthropic:Pricing` e o grava em `UsageDetails.AdditionalCounts`. O loop de ferramentas soma as chamadas. O cálculo é por chamada porque o Haiku 5.5 muda de faixa de preço conforme o prompt de cada uma. Limitações: uma chamada atendida pelo modelo de contingência de recusa é cobrada pelo preço do modelo do agente, e o multiplicador de residência de dados não é aplicado. O valor cobrado de fato está no Claude Console.
- **Duração** é calculada a partir das datas, que são gravadas em UTC.
- **Dados sensíveis:** a demanda e as respostas ficam no banco local, em texto claro. No nível de log padrão, esse conteúdo não é registrado, mas as mensagens de erro de um provedor podem citá-lo.

As migrations são aplicadas na inicialização. Para criar uma nova:

```
dotnet tool restore
dotnet ef migrations add <Nome> -p src/AIEngineeringPlatform.Infrastructure -s src/AIEngineeringPlatform.Infrastructure -o Persistence/Migrations
```

## Decisões

| Decisão | Alternativa considerada | Motivo |
|---|---|---|
| Executores tipados com `WorkflowBuilder` | `AgentWorkflowBuilder.BuildSequential` | O atalho transmite a conversa como texto e não aplicou saída estruturada nos testes. Os executores dão contexto tipado e controle sobre o que cada agente recebe |
| Contexto imutável e cumulativo | Estado compartilhado do workflow | Cada entrada fica explícita e pode ser auditada |
| Persistência a partir dos eventos | Gravação dentro dos agentes | Um único ponto de escrita, com agentes sem acoplamento ao banco |
| Validação estrita do JSON de saída | Aceitar campos ausentes | Uma resposta incompleta falha na origem, e não três etapas depois |
| ID da execução fora do contexto | Enviá-lo ao modelo | Serve à correlação e não ajuda o agente |
| Banco em `%LOCALAPPDATA%` | Arquivo na pasta do projeto | Pastas sincronizadas, como o OneDrive, podem bloquear ou corromper o SQLite |
| EF Core 10 | EF Core 11 | A versão 11 exige .NET 11 |
| Agent Framework com versão fixa | Versões flutuantes | O framework evolui rápido. O uso dele está restrito ao projeto `Agents` |

## Limitações conhecidas

- As respostas do DemoProvider são simuladas e não servem como análise técnica de uma demanda real.
- **Segurança:** build e testes rodam direto na máquina, sem contêiner, e executam o código do repositório alvo. Use apenas repositórios confiáveis. Um contêiner por execução é o próximo passo para uso compartilhado.
- As ferramentas não seguem links simbólicos de forma especial: um link dentro do repositório que aponte para fora dele é acessível.
- As cópias de trabalho, da spec e do desenvolvimento, não são apagadas automaticamente. A spec clona o repositório a cada etapa do SpecWriter e do SpecClarifier.
- Alterações não commitadas no repositório de origem não entram no clone.
- O fluxo com o Claude real foi compilado, mas ainda não foi executado contra a API.
- Uma execução de desenvolvimento que falhou recomeça do zero na nova tentativa. Não há retomada a partir da etapa que falhou.
- Se o processo for encerrado à força, a execução permanece com status "Em execução", e a spec fica em desenvolvimento sem poder ser tentada de novo pelo painel.
- O contexto cresce a cada etapa. Com modelos reais, será preciso medir o consumo de tokens.
- Uma execução com provedores reais e simulados aparece como simulada no histórico. A distinção por agente está nos detalhes.
- O PR vai contra a branch em que a pasta local estava. Se ela tiver commits que não estão no GitHub, eles entram no PR. Se a branch não existir no GitHub, a abertura do PR falha.
- Se o processo cair entre a abertura do PR e a transição do card, o card precisa ser movido à mão.
- O card é lido uma vez, quando a spec é criada. Uma mudança no card depois disso não chega à spec: edite a spec no painel ou descarte e gere outra.
- O SpecQuality não lê o repositório. Ele avalia a spec e o card, e o que depende do código fica com o SpecClarifier e com as pessoas que assinam.
- As colunas do Jira precisam existir no quadro, com transições que levem a cada uma delas. Se uma transição falhar, a spec segue, e o card precisa ser movido à mão.
- O login pelo Entra ID foi testado com testes automatizados, mas ainda não foi executado contra um tenant real. O modo de desenvolvimento foi executado no navegador.
- Os usuários fictícios do modo de desenvolvimento (ids `dev-*`) gravam no mesmo banco que o Entra ID usaria, se a configuração de `Persistence:DatabasePath` for a mesma. Use um banco próprio para testes.
- As datas do painel aparecem no fuso horário do servidor, e não no de quem acessa.
- O estado da automação (fila, cards ignorados e atividade) fica em memória e recomeça a cada inicialização. O histórico das execuções e as specs ficam no banco.
- Agent Skills não foram implementadas. Quando houver necessidade, a primeira opção é o mecanismo oficial do Agent Framework.
