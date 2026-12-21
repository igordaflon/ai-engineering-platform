# Roteiro de validação manual

Execute os comandos na raiz do repositório, no modo Demo (sem custo). Para não misturar dados de teste ao seu histórico, use um banco e uma pasta de cópias de trabalho separados:

```powershell
$env:Persistence__DatabasePath = "$env:TEMP\aiep-validacao.db"
$env:Squad__WorkspacesPath = "$env:TEMP\aiep-workspaces"
```

Para os passos com repositório, você precisa de um repositório git local com um projeto .NET que compile e tenha testes. Ele também precisa de `.squad/constitution.md` (veja [templates/constitution.md](../templates/constitution.md)). Nos comandos abaixo, `<repo>` é a pasta dele.

| # | Ação | Resultado esperado |
|---|---|---|
| 1 | `dotnet build` | Nenhum erro ou aviso |
| 2 | `dotnet run --project src/AIEngineeringPlatform.Cli -- new "Implementar uma API para consulta de limite de crédito de um estabelecimento."` | Cinco etapas concluídas, identificadas como simuladas, sem repositório |
| 3 | `... -- history` | A execução aparece com 5/5 etapas |
| 4 | `... -- show 1` | Resultados de cada etapa, com provedor e modelo |
| 5 | `... -- show 1 --json` | A entrada de cada agente contém os resultados anteriores |
| 6 | `... -- new "Implementar consulta de limite de crédito." --repo <repo>` | Seis etapas, com a verificação (build e testes passando) antes da revisão. O resumo mostra a branch `squad/...`, a cópia de trabalho e um commit |
| 7 | Na cópia de trabalho do passo 6: `git log -1 --stat` | Commit do autor "AI Squad" com `docs/squad/limitecredito.md`, sem `bin/` ou `obj/` |
| 8 | Em `<repo>`: `git status` e `git log` | Repositório original intocado |
| 9 | `... -- show 1 --json` | A entrada traz `project` com a constitution, o perfil `dotnet` e os comandos |
| 10 | Defina `$env:AI__Demo__ForceChangesRequired = "true"` e repita o passo 6 | Nove etapas: a revisão pede ajustes, e seguem a correção, a verificação final e a revisão final |
| 11 | Remova a variável anterior. Defina `$env:AI__Demo__FailAgent = "Developer"` e repita o passo 2 | Duas etapas concluídas, a terceira com falha, e as demais não executadas |
| 12 | Remova a variável anterior, defina `$env:AI__Agents__QA__Provider = "Foundry"` e execute `history` | Mensagem de configuração inválida |
| 13 | Remova a variável anterior, execute sem argumentos, inicie uma demanda e pressione Ctrl+C | Execução registrada como cancelada, com retorno ao menu |

### Jira e GitHub

Estes passos fazem alterações reais: criam uma branch e um PR no GitHub, e movem um card. Use um repositório de teste no GitHub, clonado em `<repo>` com a constitution, e um card de teste no projeto KAN, com "Critérios de aceite" e uma lista na descrição. Ainda no modo Demo, a squad só grava `docs/squad/*.md`, sem custo de IA.

| # | Ação | Resultado esperado |
|---|---|---|
| 14 | Sem `JIRA_API_TOKEN`: `... -- new --jira KAN-<n> --repo <repo>` | "Credenciais do Jira ausentes", sem execução registrada |
| 15 | Defina `JIRA_EMAIL` e `JIRA_API_TOKEN`, sem `GITHUB_TOKEN`, e repita o passo 14 | O card aparece com os critérios encontrados; a execução falha em segundos pedindo o `GITHUB_TOKEN`, sem etapas |
| 16 | Defina `$env:Jira__ReviewStatus = "Status inexistente"` e `GITHUB_TOKEN`, e repita | Falha em segundos, listando os status disponíveis para o card |
| 17 | Remova a variável anterior e repita | Sete etapas, a última "Publicação". O resumo mostra o PR e o card movido para "Aguardando validação" |
| 18 | Abra o PR | Branch `squad/KAN-<n>-...`, título `KAN-<n>: <título do card>`, descrição com requisitos, critérios de aceite em caixas de seleção, arquivos, testes, verificação e revisão |
| 19 | Abra o card no Jira | Status "Aguardando validação" e comentário com o link do PR e a seção "Consumo da execução". No Demo, ela informa consumo indisponível |
| 20 | Volte o card para o status anterior, defina `$env:AI__Demo__ForceChangesRequired = "true"` e repita o passo 17 | PR em rascunho (ou com "[Requer ajustes]" no título, se o repositório não aceitar rascunho) |
| 21 | `... -- new "Implementar consulta de limite de crédito." --repo <repo> --pr` | PR aberto, sem card e sem mudança no Jira |

Ao terminar, feche os PRs e apague as branches de teste no GitHub.

Ao terminar, remova as variáveis:

```powershell
Remove-Item Env:Persistence__DatabasePath, Env:Squad__WorkspacesPath, Env:AI__Demo__FailAgent, Env:AI__Demo__ForceChangesRequired, Env:AI__Agents__QA__Provider, Env:Jira__ReviewStatus -ErrorAction SilentlyContinue
```
