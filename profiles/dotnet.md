---
name: dotnet
build: dotnet build
test: dotnet test
format: dotnet format --verify-no-changes
---

# Perfil de stack: .NET

Padrões da plataforma para repositórios .NET. A constitution do repositório tem precedência sobre
tudo o que está aqui.

## Comandos

| Objetivo | Comando |
|---|---|
| Compilar | `dotnet build` |
| Testar | `dotnet test` |
| Verificar formatação | `dotnet format --verify-no-changes` |

Uma alteração só está pronta quando compila sem avisos novos e os testes passam.

## Convenções

- Siga a versão do .NET e da linguagem definida em `global.json`, `Directory.Build.props` ou nos `.csproj`.
- Respeite `Nullable` e `TreatWarningsAsErrors` quando estiverem ativos. Não os desative para compilar.
- Versões de pacotes: se houver `Directory.Packages.props`, adicione a versão lá, e não no `.csproj`.
- Nomes em PascalCase para tipos e membros públicos, camelCase para locais e parâmetros, `_camelCase` para campos privados.
- `async` em toda a cadeia de I/O, com `CancellationToken` repassado. Nunca `.Result` ou `.Wait()`.
- Injeção de dependência pelo container do projeto. Nada de `new` em serviços com dependências.
- Configuração via `IOptions<T>`. Segredos nunca no `appsettings.json` nem no código.
- Logs estruturados com `ILogger<T>` e placeholders nomeados, não interpolação de string.
- Prefira `record` para DTOs e contratos imutáveis.

## Testes

- Use o framework de testes que o repositório já usa (xUnit, NUnit ou MSTest). Não introduza outro.
- Um projeto de testes por projeto testado, seguindo o padrão de nomes existente.
- Nomes de teste que descrevam o comportamento: `Metodo_Cenario_ResultadoEsperado`.
- Teste regras de negócio e casos de borda. Não teste o framework.

## Checklist de revisão

- [ ] Compila sem avisos novos e os testes passam.
- [ ] Nenhum segredo, credencial ou dado pessoal no código ou nos testes.
- [ ] Entradas externas validadas; consultas parametrizadas, sem SQL concatenado.
- [ ] `CancellationToken` repassado nas operações assíncronas.
- [ ] `IDisposable` e `IAsyncDisposable` descartados (`using`).
- [ ] Sem exceções engolidas; erros com mensagem útil.
- [ ] Nenhum pacote novo sem necessidade clara.
- [ ] Alterações públicas de API documentadas.
