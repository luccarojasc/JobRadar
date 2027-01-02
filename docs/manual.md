# Manual de utilização do JobRadar

**Versão interna.** Consulte os anúncios importados em **Vagas**. Os indicadores do painel ainda estão em desenvolvimento. A instalação será documentada após a validação da distribuição para Windows.

## Cobertura das fontes

A rodada de verificação confirmou uma coleta real em pelo menos um quadro de cada fonte direta (Greenhouse, Lever e Ashby). O quadro da Voxy no Lever retornou 404. Os alertas do LinkedIn, Gupy, Indeed, Glassdoor, Vagas.com e Wellfound passaram por testes simulados. A entrega e os modelos reais ainda precisam de confirmação individual. Apenas as vagas recebidas nos alertas podem ser importadas por esse canal.

A Adzuna permanece desativada. A validação real da Remotive continua pendente por bloqueio de rede no ambiente de teste. Importar uma descrição manualmente recupera aquela oportunidade. Consulte o [registro de verificação](source-coverage.md) para os resultados por fonte.

## Configurações de coleta

Em **Configurações**, marque **Ativar**, escolha o intervalo em minutos e clique em **Salvar** na linha da fonte. Desmarque e salve para pausar. O aplicativo guarda as escolhas em `collection.json` na pasta de dados. Um bloqueio explícito pelo ambiente tem prioridade.

| Fonte | Padrão | Mínimo automático |
| --- | --- | --- |
| Greenhouse, Lever e Ashby | 360 min | 60 min |
| Páginas de carreira | 720 min | 60 min |
| Alertas do Outlook | 30 min | 30 min |

O máximo é sete dias. Salve as áreas do perfil para consultar quadros. Para alertas, conecte a conta dedicada no Windows. Remotive continua manual em **Vagas** e Adzuna permanece desativada.

**Atualizar fontes ativas** solicita uma rodada. **Atualizar** na linha limita a consulta àquela fonte. O agendador consulta até um quadro por provedor em cada rodada. Greenhouse e páginas de carreira compartilham essa capacidade. Para antecipar uma consulta concluída, aguarde 15 minutos. Limites do provedor, pausas por erro e consultas em andamento continuam valendo. **Atualizar lista** em Vagas apenas relê os dados locais.

O **Painel** exibe o sucesso mais recente entre os quadros ativos de cada grupo e avisa sobre falhas. O agendador verifica pendências a cada minuto após a rodada anterior, sem repetir todos os horários perdidos. Sob carga alta, adia novas consultas agendadas e o recálculo pendente da inicialização. Operações em andamento podem terminar. A retomada é automática.

## Descoberta de empresas

Salve as áreas e os pesos em **Perfil e modelos**. A descoberta aguarda essa configuração e depende de uma fonte habilitada. Na versão interna, os coletores ficam desligados por padrão. Consulte o [catálogo de empresas](boards.md) para verificar a cobertura.

O JobRadar verifica quadros conhecidos e reconhece empresas do catálogo em alertas importados. O acompanhamento começa quando a primeira consulta completa confirma uma vaga elegível em uma das suas áreas. A importação manual não cadastra empresas.

Os quadros comuns são consultados a cada seis horas. As páginas de carreiras da Stripe e da Brex usam a API pública do Greenhouse a cada 12 horas. Se o provedor pedir uma pausa maior, o sistema aguarda.

## Importar uma vaga

Em **Vagas → Importar uma vaga**, use um link direto de anúncio público do Greenhouse, Lever ou Ashby. Para outras fontes, deixe o link vazio e cole a descrição. Clique em **Importar para análise**. A vaga recebe uma nota se houver perfil. Sem perfil, consulte **Revisar**.

- Com a descrição preenchida, a importação é local. Um link compatível serve apenas de referência. Sem cargo, a primeira linha vira o título.
- Com apenas o link, o aplicativo consulta a API pública da fonte. No Ashby, consulta o quadro da empresa e salva somente a vaga selecionada. Se o anúncio estiver indisponível, cole a descrição.
- Cargo e empresa preenchidos manualmente têm prioridade. Sem o nome da empresa, a importação por link usa o identificador do quadro.
- Links repetidos e textos idênticos com o mesmo cargo e empresa não criam cópias. A importação não envia candidatura nem acompanha a empresa.

## Remotive

Em **Vagas**, abra **Remotive · Importação manual** e clique em **Importar da Remotive**. A consulta pública busca até 100 anúncios recentes, sem enviar seu perfil. Confira também **Revisar**. A ausência de uma vaga nessa lista parcial não encerra o anúncio.

A [API pública da Remotive](https://github.com/remotive-com/remote-jobs-api) disponibiliza anúncios com 24 horas de atraso. Nos detalhes, confira a publicação e a última sincronização local separadamente. Datas sem fuso são interpretadas como UTC. Use **Vaga via Remotive** para abrir o original. Verifique as restrições de localização antes de se candidatar.

Cada tentativa reserva pelo menos seis horas, mesmo se falhar. O intervalo persiste ao reiniciar. **Atualizar lista** consulta apenas o banco local. O fluxo foi testado com dados simulados. A validação com uma resposta real ainda está pendente.

## Adzuna

Em **Vagas**, abra **Adzuna · Desativada** para consultar o motivo. O aplicativo não consulta a Adzuna nem solicita credenciais. O link **Vaga via Adzuna** na lista e nos detalhes foi testado com vagas fictícias. A ativação depende da validação do plano gratuito, das cotas, dos campos permitidos e das regras de atribuição.

## Perfil e modelos

Preencha os dados que desejar e abra as seções para incluir ou remover itens. Cadastre cada competência uma vez, com grupo e nível de 0 a 5. Se cadastrar áreas, distribua 100% entre elas. Informe valores mensais brutos em reais inteiros, do piso absoluto ao ideal. O salário atual é opcional e independente desses limites.

Clique em **Salvar perfil** antes de mudar de página. Aguarde a confirmação. O perfil fica no SQLite local, sem criptografia própria. Os modelos de currículo têm um botão de salvamento próprio.

### Currículos por área

1. Em **Perfil e modelos**, adicione as áreas de interesse, distribua os pesos e clique em **Salvar perfil**.
2. Em **Currículos por área**, escolha **Português · Criar** ou **Inglês · Criar** na linha desejada.
3. Carregue a versão mais recente do seu arquivo `.tex` em UTF-8 ou cole o código LaTeX completo. O limite é de 250.000 caracteres. Confira o conteúdo e clique em **Salvar modelo**.
4. Use **Editar** para revisar ou substituir apenas aquela versão. **Cancelar** descarta as alterações em andamento. **Excluir modelo** exige confirmação e mantém as outras versões.

O aplicativo guarda uma cópia no SQLite local, sem criptografia própria. O arquivo de origem permanece intacto. Alterações posteriores no arquivo exigem nova importação. Guarde uma cópia de segurança do original. Apenas o código do arquivo selecionado é importado. Imagens e outros arquivos auxiliares ficam de fora.

A seleção exige uma correspondência de área e idioma. Uma versão ausente ou um idioma indefinido exige revisão. O aplicativo não traduz o conteúdo. Renomear ou remover uma área do perfil mantém os modelos salvos sob o nome anterior. Se outra janela alterar a versão aberta, copie seus ajustes antes de reabrir o perfil.

### Personalizar o currículo para uma vaga

Em **Vagas**, abra um anúncio e clique em **Personalizar currículo**. Confirme a área e o idioma. A sugestão de idioma usa palavras da descrição e pode ficar em branco. Se faltar a versão escolhida, cadastre-a em **Perfil e modelos**.

Clique em **Gerar prévia** para comparar o modelo salvo com a proposta. Cada geração consulta a versão local mais recente. A prévia é temporária e não registra candidatura. Confira o resultado antes de prosseguir. Use **Baixar PDF de uma página** após a revisão.

#### Gerar o PDF

A exportação usa `pdflatex` e `pdfinfo` (Poppler) instalados e disponíveis no PATH do aplicativo. Use um modelo LaTeX de confiança que possa ser compilado localmente com os pacotes já instalados. O compilador roda em uma pasta temporária com execução de comandos externos desabilitada. Use a janela de download para escolher onde salvar `curriculo.pdf`.

Se o documento passar de uma página, ajuste apenas os trechos editáveis. Você também pode tentar **Ocultar competências simples sem correspondência** e gerar outra prévia. O aplicativo preserva o layout do LaTeX e libera o arquivo após confirmar a contagem. Se a base ou a proposta mudou, gere uma nova prévia antes de baixar.

#### Marcar o que pode mudar

No código LaTeX da cópia local, use comentários em linhas próprias. Por exemplo, para permitir a reordenação de duas competências dentro de uma lista existente, use o seguinte trecho.

```tex
\begin{itemize}
% JR:skills
\item CSS
% JR:next
\item SQL
% JR:end
\end{itemize}
```

Separe itens completos com `% JR:next` e termine cada bloco com `% JR:end`. Não aninhe blocos. Um modelo sem marcações permanece igual. Marcações incompletas impedem a geração.

| Início | Conteúdo e regras |
| --- | --- |
| `% JR:summary` | Frases independentes do resumo. A prévia muda apenas a ordem. |
| `% JR:skills` | Competências. A opção de ocultar remove da prévia apenas itens simples iniciados por `\item`, sem números nem comandos internos, quando há alguma competência correspondente no bloco. |
| `% JR:experience` | Experiências completas. Mantenha empresa, cargo, datas e descrição juntos em cada item. |
| `% JR:keywords` | Palavras-chave existentes, ordenadas por correspondência. |

O sistema prioriza itens com mais termos em comum com o título e a descrição da vaga. Empates mantêm a ordem inicial. Em competências e palavras-chave, pode expandir rótulos isolados de lista de JS para JavaScript, Postgres para PostgreSQL e NodeJS para Node.js quando o anúncio usa a forma completa.

Deixe título profissional, formação, TCC, projetos e certificações fora dos blocos. O aplicativo depende da marcação correta e não verifica a veracidade do texto cadastrado. Não copie requisitos da vaga como se fossem qualificações próprias.

## Outlook dedicado

Em **Perfil e modelos**, abra **Outlook**. O recurso exige Windows e o [registro do aplicativo na Microsoft](outlook.md). Informe o endereço principal da conta pessoal dedicada às vagas. Clique em **Conectar com a Microsoft** e confira as permissões no navegador. Digite sua senha somente no site da Microsoft.

As permissões delegadas permitem ler a caixa postal inteira e enviar mensagens. Nesta versão, **Verificar Caixa de Entrada** consulta uma página por vez e mostra somente quantidades. A verificação ignora cópias de relatórios, mensagens próprias e rascunhos. Não envia ou altera mensagens.

**Importar alertas** consulta uma página de mensagens e busca o conteúdo dos alertas reconhecidos do LinkedIn, Gupy, Indeed, Glassdoor, Vagas.com e Wellfound. A importação salva os campos extraídos da vaga e o link direto, sem guardar o corpo do e-mail. Se houver mais páginas, clique novamente. Em **Vagas**, use **Atualizar lista**. O diagnóstico e a importação avançam separadamente.

Ao atualizar para a versão com seis fontes, o JobRadar volta ao início da consulta de alertas para localizar mensagens antigas que ainda estão na Caixa de Entrada. Vagas já importadas da mesma fonte mantêm seu histórico.

Para iniciar com a consulta automática de alertas habilitada, configure `Outlook__Alerts=true` antes de abrir o aplicativo. Por padrão, a importação é manual. Links indiretos e formatos desconhecidos podem ficar de fora. A ausência de novos alertas não encerra vagas.

**Desconectar neste dispositivo** remove a sessão protegida e os pontos de retomada locais. Para revogar o consentimento, use também as configurações da conta Microsoft.

## Avaliação de vagas

A API local calcula as notas ao salvar o perfil e ao importar anúncios. O endereço `GET /api/jobs/{id}/score` retorna a versão, a data, os componentes, as inferências e os motivos de exclusão. Sem avaliação, a resposta é 204. Vagas descartadas ficam ocultas.

A nota geral soma área (25), técnica (30), experiência e senioridade (15), salário (15), localização (10) e modalidade (5). Salário ausente, estrangeiro ou sem base mensal comparável sai do denominador. Assim, 68 de 85 equivale a 80 de 100. As faixas começam em 85, 75, 65 e 50, antes de arredondar. Os demais dados ausentes ficam sinalizados e não rendem pontos.

A nota técnica considera apenas grupos identificados. Requisitos obrigatórios valem até 20, desejáveis até 5 e transferíveis até 5. Cada nível vale um quinto do crédito. Tecnologias relacionadas podem valer metade. Menções na descrição são inferências de baixa confiança. Certificados obrigatórios exigem correspondência pelo nome cadastrado.

Critérios provisórios para revisão no piloto

- Júnior e trainee recebem 5 pontos de senioridade e pleno recebe 3 em uma trilha separada. A duração profissional cobre até 10 pontos, proporcionalmente aos anos exigidos. A estimativa usa a maior duração explícita em anos no campo de experiência. Confira a relevância. Projetos e formação não contam como tempo de emprego.
- Se a faixa salarial cruzar limites de pontuação ou elegibilidade, a vaga fica para conferência sem o componente salarial.
- Em sobreposições, prevalece a área com maior peso. Pesos iguais compartilham a posição. O reconhecimento de títulos e regiões é aproximado, sem geocodificação. Para uma UF configurada, o filtro presencial e híbrido reconhece siglas estaduais e uma lista limitada de locais no exterior. Revise anúncios com várias cidades, distâncias e restrições de residência.

## Janela para Windows

A janela do JobRadar requer o Microsoft Edge WebView2 Runtime. Ela abre a interface local e inicia a API automaticamente. Links externos de vagas abrem no navegador padrão. Nesta versão interna, fechar a janela encerra o processo. O funcionamento em segundo plano descrito adiante está previsto para uma etapa posterior.

## Conexão local

Abra o endereço exibido no terminal após iniciar a API. A mensagem **Conectado à API local** confirma a comunicação com o aplicativo. Se a consulta falhar, clique em **Tentar novamente**. Após reiniciar a API, abra o novo endereço, pois a porta pode mudar.

## Navegação e aparência

Use o menu superior para mudar de seção. Em janelas estreitas, selecione **Menu** para ver as opções. Escolha **Tema escuro** ou **Tema claro** para mudar a aparência. A preferência fica salva neste computador. Um traço no painel indica um valor ainda indisponível.

## Dados locais

Nesta versão interna, a API cria o banco em `%LOCALAPPDATA%\JobRadar\JobRadar.db` no Windows. Mover o executável deixa os dados no computador de origem. O banco não é criptografado e não há cópia de segurança automática. Mantenha a pasta privada.

## Coleta interna

A importação do Greenhouse, do Lever e do Ashby está disponível para testes de desenvolvimento. Ela fica desativada por padrão. Abra **Vagas** e use **Atualizar lista** para consultar os anúncios já importados. Esse botão não inicia uma coleta.

## Encontrar uma vaga

No painel, abra **Vagas**. Pesquise uma palavra-chave ou filtre por empresa, área, localização e modalidade. A lista usa a nota geral em ordem decrescente e prioriza vagas recentes em caso de empate. A nota técnica mostra a compatibilidade com os requisitos. Abra a vaga para entender os pontos e conferir quais informações foram estimadas.

O indicador ao lado do título identifica vagas ainda não visualizadas. Abrir os detalhes registra a primeira leitura. Use **Ainda não visualizadas** para ocultar as já abertas. A escolha de 10, 20, 25 ou 50 vagas por página fica salva localmente.

**Principal** reúne vagas júnior e trainee com área reconhecida. **Pleno** tem sua própria lista. **Revisar** inclui vagas sem nota, com senioridade desconhecida ou de entrada sem área reconhecida. **Desenvolvimento** está reservada até o piloto. O histórico mostra o envio confirmado mais recente a outra vaga da mesma empresa.

Pressione Ctrl + K para pesquisar. Com o foco no título de uma vaga, use as setas para cima e para baixo, Enter para abrir e Esc para fechar os detalhes. Use S para salvar e D para abrir o descarte.

## Salvar e descartar

Clique em **Salvar** na lista ou nos detalhes. A vaga também aparece em **Salvas** e permanece disponível após reiniciar o aplicativo. Salvar não envia uma candidatura.

Clique em **Descartar**, escolha um motivo se desejar e confirme. A vaga sai das listas. Use **Desfazer** em até dez segundos para restaurá-la. Recarregar a tela mantém o prazo original. Após o prazo, o aplicativo remove a descrição, os requisitos, os links e as notas de compatibilidade. O histórico de envio e as anotações pessoais são preservados. Se o aplicativo estiver fechado, a limpeza ocorrerá ao iniciar.

## Publicações da mesma vaga

O JobRadar agrupa anúncios quando identifica a mesma requisição ou o mesmo link de vaga. Em caso de dúvida, mantém os anúncios separados. Uma coleta incompleta preserva as vagas anteriores. O encerramento da última publicação mantém o histórico da candidatura e não indica reprovação.

## Preparar materiais

Marque **Preparar** em uma ou mais vagas e abra **Preparação**. A seleção acompanha as mudanças de página e filtro durante a sessão. Depois de revisar os materiais, clique em **Concluir revisão e avançar**. Use **Retirar da seleção** para pular uma vaga. A fila é temporária e pode ser retomada enquanto o aplicativo estiver aberto. Confira idioma, modelo, resumo e competências. Revise a versão de uma página. A carta de apresentação só será preparada quando o anúncio exigir. Confira os dados antes de copiar qualquer resposta.

## Enviar e acompanhar

Em Vagas ou Preparação, clique em **Abrir formulário original**. Após enviar no site, escolha **Já enviei a candidatura** e **Confirmar envio realizado**. O JobRadar exibe a data do registro e, quando houver, a candidatura anterior mais recente à mesma empresa. Preparar um currículo por si só não registra candidatura enviada. O histórico mantém o processo e suas etapas, sem anexar cópias de currículos ou respostas finais.

Em **Candidaturas**, arraste o cartão para a coluna desejada e solte sobre a etapa correspondente. Abra o cartão para consultar ou editar uma anotação. A etapa **Sem retorno** é manual.

## Preservar dados

Faça uma exportação privada antes de mudar de computador. O CSV serve para consultar as listas em uma planilha. A migração completa usa uma exportação específica. Não há backup automático. Ao mudar de dispositivo, conecte o e-mail novamente.

## Encerrar

Fechar a janela mantém as coletas em segundo plano. Para interrompê-las, escolha **Sair** no ícone da bandeja do Windows.

### Carta de apresentação exigida

Em **Vagas**, abra o anúncio e expanda **Carta de apresentação**. Se o anúncio ou formulário exigir carta, marque a confirmação. Confira o idioma e escreva um parágrafo sobre sua experiência ou motivação. Use o idioma escolhido também no parágrafo.

Clique em **Gerar rascunho da carta**. O aplicativo usa o cargo, a empresa e o parágrafo informado. Revise o texto, acrescente sua assinatura e use **Copiar carta**. O rascunho fica disponível até fechar os detalhes da vaga. A entrega é feita no formulário externo.

### Respostas reutilizáveis

Em **Perfil e modelos → Banco de respostas**, adicione a pergunta, o idioma e o texto. Os modelos ficam no SQLite local. Use **Editar resposta** para atualizar o conteúdo ou confirmar a exclusão.

Durante a revisão de uma vaga em **Preparação**, abra **Respostas para copiar**. Copie a resposta desejada ou use **Adaptar para esta vaga** para ajustar o texto antes de copiar. O ajuste fica disponível enquanto essa vaga estiver aberta. Para atualizar o modelo salvo, edite-o no perfil.

### Quadro de candidaturas

Abra **Candidaturas** para consultar as vagas salvas e os envios registrados. Arraste um cartão para uma das etapas que aparecem durante o movimento, inclusive na coluna atual. Pelo teclado, use **Espaço** para pegar o cartão, as **setas** para escolher a etapa, **Espaço** para soltar e **Esc** para cancelar.

Se o destino pressupõe um envio ainda sem registro, confirme apenas se você já enviou a candidatura no site. As mudanças ficam salvas no SQLite. Uma candidatura enviada continua no quadro se o anúncio for encerrado.

### Notas e histórico

Edite a **Nota da vaga** nos detalhes de **Vagas**. Em **Candidaturas**, clique em **Notas e histórico** no cartão para editar essa mesma nota ou registrar uma **Nota da candidatura**. Cada campo tem seu próprio botão de salvamento. Para apagar uma nota, limpe o campo e salve.

O painel mostra a etapa atual e os eventos registrados, do mais recente ao mais antigo, com data e hora locais. Para mudar a etapa, feche os detalhes e arraste o cartão no quadro.

### Respostas de recrutamento no Outlook

Em **Perfil e modelos → Outlook**, use **Verificar respostas de recrutamento** para consultar uma página da Caixa de Entrada. Em **Configurações**, você pode habilitar a consulta automática separadamente dos alertas. O intervalo inicial é de dez minutos.

A atualização exige um assunto reconhecido, um remetente compatível e o link exato registrado de uma única candidatura acompanhada. A primeira versão reconhece assuntos explícitos em português e inglês para comprovante de recebimento, convite de entrevista ou teste e rejeição. A lista de remetentes cobre domínios selecionados do Greenhouse, Lever e Ashby e o domínio da empresa, quando já registrado. Convites exigem texto que confirme a intenção de convidar.

Um comprovante compatível registra a data do envio. Um convite ligado a uma candidatura enviada registra a etapa e a primeira resposta substantiva. Uma rejeição genérica registra o resultado. Para contar como resposta substantiva, o texto deve mencionar a análise da candidatura. Mensagens ambíguas, repetidas ou anteriores à última etapa ficam no Outlook. **Sem retorno** continua sendo uma etapa manual. O conteúdo dos e-mails não fica no banco do JobRadar.

### Indicadores do Painel

O **Painel** conta as vagas visíveis novas desde meia-noite, as de nota geral a partir de 85 e as ainda não visualizadas. **Aguardando envio** conta vagas abertas na etapa **Pronta**. **Enviadas na semana** conta os envios desde segunda-feira e **Processos ativos** acompanha candidaturas enviadas que ainda estão entre o envio e a decisão.

Na **Taxa de retorno**, escolha 7, 30 ou 90 dias incluindo hoje. O cálculo divide os envios com resposta efetiva pelo total de envios no período. A resposta conta no período do envio original, inclusive quando chega depois. Sem envios, o painel exibe um travessão. As datas do período usam o fuso de São Paulo.

**Última coleta das fontes** mostra a atualização mais recente e mantém os horários e estados de cada grupo à vista.

### Resumos e alertas por e-mail

O painel **Outlook** mostra se os resumos e os alertas importantes estão ativos. Quando habilitados, os resumos chegam à conta dedicada às 08h todos os dias e às 18h aos domingos (horário de São Paulo). Os alertas destacam contatos, entrevistas, testes e propostas registrados. Consulte o [guia de configuração do Outlook](outlook.md#scheduled-summaries-and-important-alerts).

### Exportar listas em CSV

Em **Vagas**, clique em **Exportar CSV** para baixar todas as vagas da aba atual que correspondem aos filtros, mesmo quando a lista tem várias páginas. Em **Candidaturas**, o botão exporta os cartões do quadro, incluindo vagas salvas e etapas encerradas.

Os arquivos usam UTF-8 com BOM e ponto e vírgula como separador. As datas no CSV estão em UTC. As etapas usam os códigos do JobRadar. Os campos de salário preservam moeda, período e unidade menor, como centavos para BRL. Notas, currículos, respostas e dados de acesso ficam fora da exportação.

### Cópia local dos dados

Em **Configurações → Dados locais**, clique em **Exportar dados locais** para salvar uma cópia JSON com perfil, competências, preferências do SQLite, vagas, candidaturas, histórico, notas e modelos. O arquivo contém dados pessoais em texto legível. Guarde-o fora do repositório e em um local privado.

Para restaurar, escolha o arquivo em uma instalação com banco vazio, confirme e clique em **Importar dados locais**. A restauração inclui as preferências da cópia e aceita arquivos de até 25 MiB. O aplicativo valida o formato e grava os dados em uma única transação. Um banco que já contém vagas, perfil ou modelos recusa a importação.

A cópia inclui apenas dados do SQLite. Conexão Outlook, tokens, cursores, arquivos de configuração do ambiente, logs e arquivos exportados ficam fora dela. Vincule novamente a conta Outlook no dispositivo de destino, caso deseje usá-la.

### Navegação por teclado e telas estreitas

Use **Tab** e **Ir para o conteúdo** para entrar na área principal. No menu compacto, **Esc** fecha o menu e devolve o foco ao botão. Em **Vagas**, **Ctrl+K** (ou **⌘+K**) foca a busca. Com o título de uma vaga em foco, use as setas para percorrer vagas e páginas, **Home/End** para ir às extremidades da página, **Enter** para abrir, **S** para salvar e **D** para iniciar o descarte. **Esc** fecha os detalhes ou cancela o descarte.

Em telas estreitas, a lista de vagas usa cartões e o quadro de candidaturas permite rolagem horizontal dentro do próprio quadro. Os comandos de teclado também aparecem em **Atalhos**.
