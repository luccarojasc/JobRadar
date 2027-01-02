# JobRadar

[English](README.md) · [Backlog](BACKLOG.md) · [Alterações](CHANGELOG.md) · [Manual de utilização](docs/manual.md)

O JobRadar será um aplicativo para Windows que ajuda a encontrar vagas, comparar requisitos e acompanhar candidaturas. A pessoa candidata revisa o material e faz o envio no site da empresa.

**Em desenvolvimento.** O ASP.NET Core serve a página React e a API na mesma porta local. A primeira distribuição do executável para Windows está prevista para a v1.0.0.

## Verificar uma instalação limpa

Use o SDK .NET 10 indicado em global.json e o Node.js 24.22.3 x64. Na raiz do repositório, execute as mesmas verificações da CI. O build web inclui a validação de tipos do TypeScript.

```sh
cd web
npm ci
npm run build
npm test
cd ..
dotnet restore --locked-mode
dotnet build -c Release --no-restore
dotnet test -c Release --no-build
```

Compile a interface como indicado acima. Na raiz do repositório, execute `dotnet run --project api` e abra o endereço `http://127.0.0.1` mostrado no terminal, incluindo a porta. A página consulta `/health` na mesma origem.

## Aplicativo para Windows

Após compilar a interface, execute `dotnet run --project desktop` no Windows x64 com o SDK .NET 10 e o Microsoft Edge WebView2 Runtime. A janela inicia sua própria API local. Fechá-la encerra esta versão interna. A bandeja está prevista para a JR-041.

Use o menu superior para navegar. O tema claro ou escuro fica salvo no SQLite entre sessões. Os indicadores aguardam a implementação da coleta e dos relatórios.

Para testes internos, siga o [roteiro do piloto](docs/pilot.md). Mantenha os dados do teste fora do repositório.

Consulte a [verificação das 11 fontes](docs/source-coverage.md) para distinguir validações reais, simulações e pendências.

Em **Vagas**, filtre os anúncios importados e navegue pelas páginas. Abrir os detalhes registra a primeira leitura. Vagas sem nota ou de entrada sem área reconhecida aparecem em **Revisar**. Use S para salvar ou D para abrir o descarte. Você pode desfazer em até dez segundos.

Em **Perfil e modelos**, edite seu perfil, competências e preferências de busca. Salvar recalcula as vagas abertas. Consulte a nota em `GET /api/jobs/{id}/score`.

Consulte a [configuração do Outlook](docs/outlook.md) para login opcional no Windows, verificação da Caixa de Entrada e importação de alertas do LinkedIn, Gupy, Indeed, Glassdoor, Vagas.com e Wellfound.

Use **Vagas → Importar uma vaga** para importar um link direto do Greenhouse, Lever ou Ashby ou colar uma descrição para análise local.

Use **Vagas → Remotive → Importar da Remotive** para consultar a API pública. Veja os [limites e a validação](docs/manual.md#remotive).

A Adzuna está desativada. Os testes usam respostas simuladas. Ainda é preciso confirmar limites do plano, campos permitidos e regras de atribuição.

Em **Perfil e modelos → Currículos por área**, salve os modelos LaTeX em português e inglês. Consulte o [manual](docs/manual.md#currículos-por-área) para editar ou excluir uma versão. A exportação em PDF exige pdflatex e pdfinfo (Poppler) no PATH.

Abra uma vaga e clique em **Personalizar currículo** para comparar a base local com a prévia temporária. Consulte o [guia de marcações](docs/manual.md#marcar-o-que-pode-mudar).

## Banco local

Execute `dotnet run --project api` para aplicar as migrações do EF Core antes de iniciar a API. No Windows, o arquivo SQLite fica em `%LOCALAPPDATA%\JobRadar\JobRadar.db`. O banco começa vazio. Os testes usam diretórios temporários.

Abra **Configurações** para ativar, pausar, ajustar intervalos e solicitar uma atualização. Preferências salvas substituem os valores iniciais. Variáveis explicitamente definidas como `false` bloqueiam as respectivas fontes.

O agendador usa [identificadores públicos](docs/boards.md) para descobrir empresas. Greenhouse, Lever e Ashby ficam desativados por padrão. Para um teste interno, defina `Collection__Greenhouse=true`, `Collection__Lever=true` ou `Collection__Ashby=true` antes de iniciar. Salve o perfil antes da descoberta. A primeira coleta mantém ativos os quadros com vagas elegíveis em áreas do perfil.
O Greenhouse também atende [páginas de carreira e empresas reconhecidas em alertas](docs/boards.md#career-feeds-and-alert-leads). A descoberta aguarda a configuração das áreas do perfil.

Uma coleta completa encerra os anúncios ausentes apenas no quadro consultado. A vaga continua aberta enquanto houver outra publicação ativa. A identificação usa a requisição no quadro ou o endereço verificado do anúncio.

## Fluxo previsto

1. Reunir anúncios públicos e alertas, agrupando publicações duplicadas quando houver confirmação.
2. Comparar a compatibilidade técnica com a nota geral e conferir dados ausentes ou estimados.
3. Preparar um currículo de uma página no idioma da vaga e revisar cada candidatura.
4. Enviar no site original, confirmar o envio e acompanhar o processo no Kanban.

## Tecnologias e contribuições

A arquitetura proposta usa ASP.NET Core, EF Core, SQLite, React, TypeScript e WebView2. A interface será em português do Brasil, inicialmente para uso individual no Windows.

Mantenha dados pessoais, credenciais, exportações e mensagens reais fora do repositório. Use exemplos fictícios nos testes. Consulte as tarefas no backlog.
