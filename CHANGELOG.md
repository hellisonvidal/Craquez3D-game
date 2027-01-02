# Changelog

Formato: [Versionamento Semântico](https://semver.org/lang/pt-BR/). A versão do app vem do arquivo `VERSION`.

## [1.30.1] — 2027-01-02
- **Correção de compilação URP (`CS0200`):** removida a atribuição direta às propriedades somente leitura `cascade2Split` e `cascade4Split` de `UniversalRenderPipelineAsset` em `GameSettings.Aplicar()`, passando a gravar `m_Cascade2Split` e `m_Cascade4Split` diretamente via `SerializedObject` em `CraquezSetup.SetupUrp()`.

## [1.30.0] — 2027-01-02
- **Tiro de meta conforme a Regra 16 da IFAB (sem uso das mãos e adversários fora da área):** a bola agora inicia diretamente posicionada sobre o gramado da pequena área (`forbidHands = true` em `GoalkeeperAI.TakeGoalKick`, sem o goleiro carregar ou depositar a bola com as mãos e sem soltar `Phase` prematuramente para `Fase.Jogo` antes do chute), preservando a isenção de impedimento (Regra 11.3) e mantendo todos os jogadores adversários (IA e usuário) obrigatoriamente fora da grande área (`> 16,5 m`) até a bola ser efetivamente chutada em jogo.
- **Fim do sombreamento preto no topo dos gols e malha detalhada das traves/redes:** corrigida a orientação invertida dos triângulos e normais de `RedeTeto`, `RedeFundo` e `RedeLateralD` em `GoalNet` (que apontavam para baixo/dentro e escureciam sob a luz solar), ancorado o teto da rede abaixo da crista do travessão sem auto-sombreamento (`ShadowCastingMode.Off`), e reconstruída toda a estrutura dos gols com tubos suaves de 28 segmentos, juntas esféricas nos ângulos superiores (sem Z-fighting) e painéis de rede deformáveis de alta densidade.
- **Cenário 3D externo ao estádio (`StadiumSurroundings`):** eliminada a massa cinza ao redor da arena com a construção de um entorno 3D panorâmico completo em malhas estáticas combinadas — esplanada pavimentada e alamedas de acesso, anel de parques e colinas verdes, cadeia de montanhas no horizonte, skyline urbano 3D com fachadas e janelas iluminadas (reativas à chuva/tempestade), bosque com mais de 100 árvores 3D, 4 torres físicas de iluminação alinhadas aos refletores e cores naturais de horizonte no skybox.
- **Malha detalhada do gramado, mapa de sombras URP e grama 3D instanciada:**
  - **Malha detalhada (`PitchBuilder`):** gramado subdividido em 12.288 triângulos (`96 × 64` segmentos) com micro-relevo natural, caimento perimetral de drenagem, normais suaves e marcações subdivididas (círculo central e arcos com passo de `1,5°` e marcas de `32` segmentos).
  - **Mapa de sombras (`CraquezSetup`, `GameSettings`, `WeatherSystem`):** shadow map principal elevado para `4096 px` com 4 cascatas calibradas até `138 m`, atlas de `2048 px` habilitado para sombras reais projetadas pelos refletores do estádio na Chuva e na Tempestade, bias ajustado sem descolamento nos pés e sombras mantidas ativas em todos os níveis de qualidade.
  - **Grama 3D instanciada (`InstancedGrassField`):** até ~54.000 lâminas curvas 3D renderizadas via GPU Instancing (`Graphics.DrawMeshInstanced`, zero alocação por quadro), sincronizadas com as 24 faixas de corte claro/escuro, recebendo sombras em tempo real, ondulando com as rajadas de vento e submergindo nas poças d'água.

## [1.29.0] — 2026-12-25
- **Postura parada firme e natural (fim das pernas balançando parados):** substituído o clipe de alongamento/aquecimento `Jogador/Idle` (que dobrava e abria as pernas de um lado para o outro repetidamente) pela postura atlética firme `Jogador/Jogadas/Parado` nos jogadores de linha e na arbitragem, com ambos os pés plantados no gramado, respiração sutil no tronco e zona morta estacionária ampliada em `LocomotionAnim`.
- **Tempestade sem poças na saída de bola e aderência calibrada:** o círculo central (`PuddleField.Place`, raio >= 10,6 m + borda da poça) agora permanece livre de poças d'água para não prender o passe inicial, e o arrasto hidrodinâmico / limiar de parada em `BallPhysics` foram calibrados para parar bolas rolando naturalmente sem "colar" passes recém-batidos no pé do cobrador.
- **Saída de bola com toque único limpo (sem puxar a bola antes do passe):** em cobranças de bola parada (`deadBallKick`), a bola permanece 100% imóvel na marca central até o contato real do pé em `DoContact()` (eliminando a aproximação magnética pré-chute que puxava a bola para o pé de apoio antes da batida), o cobrador fica posicionado no ponto exato do pé direito sem caminhar ao inclinar o analógico para mirar, o passo inicial de corrida de `ChuteRasteiro` é omitido quando parado e o passe de saída sempre busca um companheiro no próprio campo.

## [1.28.0] — 2026-12-24
- **Três uniformes por equipe (32 clubes):** todos os 32 clubes agora contam com 3 uniformes distintos — **I • Titular**, **II • Reserva** e **III • Alternativo** (`TeamData.alternativo` e `TeamData.Uniforme(0..2)`), com cores contrastantes, padrões variados (`Liso`, `Listras`, `Aros`, `Metades`, `Faixa`, `Diagonal`, `Xadrez`), escudos aplicados na camisa e resolução automática das cores dos goleiros sem conflito com nenhum dos uniformes em campo.
- **Tela de escolha das equipes dividida ao meio (Mandante | Visitante):** `Tela.Times` foi redesenhada em duas metades simétricas separadas ao centro pelo emblema `VS` — metade esquerda para o **Mandante (Casa)** e metade direita para o **Visitante (Fora)** — cada uma com vitrine do clube e escudo em alta definição, alternância de quem você controla (`Você` / `CPU`), seletor e cartões visuais clicáveis dos **3 uniformes** (ilustração completa de camisa, padrão, gola, mini escudo, calção e meiões) e grade própria dos 32 escudos para escolha rápida.
- **Persistência e aplicação na partida:** `GameSettings.UniformeMandante` e `GameSettings.UniformeVisitante` salvam os uniformes escolhidos e `MatchSession.Begin` aplica exatamente os uniformes selecionados nas texturas dos atletas, no placar e no radar.

## [1.27.0] — 2026-12-24
- **Alinhamento de chutes e fim de deslizamentos em ações:** o atleta agora gira rapidamente e planta o pé de apoio atrás da bola na direção exata do chute/passe antes do contato, retoma a corrida imediatamente após o follow-through sem arrastar a pose parada, não interrompe corridas rápidas com o clipe parado `Dominio` e mantém passada frontal completa nas curvas em velocidade.
- **Goleiros 100% Mixamo e caminhar corrigido:** todas as 19 animações Mixamo dos goleiros estão ativas (removidos os clipes sintéticos rígidos de tiro de meta e pegar bola); postura base transita entre `GK_Espera` (ereto, braços naturais) e `GK_Pronto` (alerta), encadeamento `GK_Caido` → `GK_Levantar`, gestos `GK_Orientar` e `GK_Frustracao` sem deslizar, caminhada natural com a bola nas mãos até a entrada da área e passadas reais no tiro de meta.
- **Escudos nos clubes e nas telas de seleção:** escudos com moldura dupla e relevo aplicados tanto nos uniformes de linha quanto nos de goleiro, miniatura nos seletores, vitrine Mandante × Visitante com escudos em alta definição, galeria clicável com os 32 escudos na tela de Escolha dos Times, escudos no cabeçalho de Configurações da Partida e nos confrontos da Copa.
- **Tempestade e retenção da bola nas poças:** poças distribuídas simetricamente pelos dois lados e meio-campo, Tempestade intensificada (34 poças maiores, gramado já encharcado, mais relâmpagos e rastro de água) e arrasto hidrodinâmico forte que amortece quiques, pesa na condução e faz passes rasteiros e bolas rolando pararem dentro das poças.

## [1.26.0] — 2026-12-23
- **Locomoção direcional 2D Mixamo (jogadores e arbitragem):** adicionadas animações Mixamo de deslocamento lateral (`DeslocarEsq` / `DeslocarDir`) e recuo de costas (`Recuar`) aos controladores de jogadores de linha e árbitros/assistentes, eliminando o deslizamento lateral/de costas ao cercar (`L2`), marcar ou acompanhar o lance de frente para a bola.
- **Sincronia exata pé-gramado sem diluição com pose parada:** a calibração agora garante `limiar = velocidadeRealDaPassada * timeScale` em todos os clipes (corrigindo clipes exportados a 24 fps como `Trote` e `Disparada`) e o novo `LocomotionAnim.Drive2D` mantém a passada completa em velocidades baixas escalando o ritmo proporcionalmente para jogadores, árbitros e goleiros.

## [1.25.0] — 2026-12-23
- **Pés sem deslizar (jogadores e árbitros):** a calibração da locomoção media só o tornozelo e subestimava a passada das corridas (ex.: Disparada 2,9 m/s, Trote 1,5 m/s), fazendo a animação ficar lenta para a velocidade real. Agora mede o ponto de apoio real (calcanhar ou ponta) com o dobro de amostras e valida cada clipe numa faixa plausível (Andar 1,1–1,9; Trote 2,6–4,2; Correr 4,4–6,8; Disparada 6,4–9,5 m/s).
- **Goleiros sem deslizar:** o blend 2D (frente, trás, lados) passou a ser calibrado pela passada real de cada clipe Mixamo; a velocidade é dividida pela escala do corpo, a reprodução acelera acima da passada do clipe e o deslocamento lateral fica limitado ao que a animação consegue acompanhar.

## [1.24.0] — 2026-12-23
- **Condução de bola:** toques cadenciados conforme a velocidade (um a cada ~2 passadas), empurrão menor e guia mais suave entre toques, para a bola rolar à frente do pé em vez de ficar grudada.
- **Goleiro:** a bola encaixada fica exatamente entre as palmas (sem puxar para o peito), sincronizada sem atraso de quadro, e as luvas seguram a bola também após defesas com mergulho.

## [1.23.0] — 2026-12-22
- **Chutes e passes sincronizados:** a bola só sai quando o pé alcança a janela de contato da animação (limite de segurança bem mais tardio, janela de impacto reajustada).
- **Saída de bola:** o cobrador já começa parado e em posição fixa junto à bola, apenas girando o corpo, até o passe.
- **Novos menus do Amistoso:** primeiro "Escolha dos times" (seu clube, adversário, mando de campo) e depois "Configurações da partida" (clima, duração, dificuldade, VAR, tática da equipe, exibição), com botões Continuar/Voltar/Iniciar.

## [1.22.0] — 2026-12-22
- **Amistoso:** "Jogo-treino" renomeado para "Amistoso" em todos os menus e botões.
- **Câmera:** nova câmera "Rente ao Jogo" (muito próxima e baixa), disponível no ciclo de câmeras.
- **Cabeceio:** jogadores só pulam para cabecear com a bola realmente alta e ao alcance.
- **Goleiro:** as duas luvas seguram a bola encaixada (sem bola flutuando e braços abertos); mapeamento de velocidade da caminhada ajustado para não deslizar.
- **Condução/locomoção:** em velocidades baixas o jogador mantém o passo de caminhada com ritmo proporcional (sem deslizar).
- **Colisões:** separação entre jogadores gradual, sem deslocamentos bruscos.

## [1.21.0] — 2026-12-18

- **Movimentação, quedas e levantadas dos jogadores 100% Mixamo (`CraquezSetup.cs`, `PlayerController.cs`):**
  - Substituídos os clipes sintéticos de queda, caído e levantada (`Jogador/Jogadas/Queda`, `QuedaCostas`, `CaidoDor`, `Levantar`) pelas animações Humanoid gratuitas do Mixamo (`GK_Mergulho` normal/espelhado -> `GK_Caido` -> `GK_Levantar`), com transição fluida ao cair, permanecer no gramado e voltar à locomoção.
  - Locomoção principal dos jogadores e árbitros agora usa exclusivamente os clipes Mixamo (`Idle`, `Andar`, `Trote`, `Correr`, `Disparada`) sem sobrescrita sintética (`Parado`, `Freada`, `Arrancada`), com escalas de velocidade monotônicas no sprint.
  - Dribles, cortes, puxadas, domínios, passes, carrinhos e posicionamento de bola agora usam diretamente clipes Mixamo (`Drible`, `Dominio`, `ChuteRasteiro`, `ChuteColocado`, `Carrinho` sem estado duplicado, `GK_PosicionarBola` e `GK_Frustracao`).
- **Correção do goleiro pulando antes do jogador chutar (`GoalkeeperAI.cs`):**
  - A leitura proativa de ameaças (`UpdateArcPositioning`) não aciona mais mergulhos enquanto o atacante está apenas conduzindo a bola nos pés — só reage a chutes efetivamente batidos, cabeçadas ou rebotes rápidos.
  - `HandleShot` ignora passes/toques lentos (`<= 5,5 m/s` em direção ao gol) e sincroniza o início do mergulho/salto com a chegada da bola (`Max(reaction, t - 0,42 s)`), mantendo o goleiro acompanhando em pé em chutes de longa distância antes de saltar no tempo certo.
  - `React()` revalida velocidade, posse do atacante e tempo até o impacto (`tImpact > 0,56 s` reagenda em vez de cair cedo).
- **Cobrança de escanteio com tomada de distância e corrida de aproximação (`MatchSession.cs`, `MatchPlayer.cs`):**
  - Ao depositar a bola no escanteio, o cobrador agora recua `3,4 m` na diagonal atrás do quarto de círculo (`CornerRunUpDist`), virado para a bola e a grande área.
  - No momento da cobrança (IA ou jogador humano), o cobrador executa a corrida de aproximação (`CornerRunUpToBall`) até o ponto de batida antes de cruzar ou tocar curto, sem interferência da IA de bola parada.

## [1.20.0] — 2026-12-18

- **Arremesso lateral cobrado atrás da linha lateral (`MatchSession.cs`):**
  - Aumentada a distância de posicionamento atrás da linha (`LateralBehindLine = 0,85 m`) e adicionada `PinLateralTakerBehindLine` para manter o cobrador com os dois pés fora de campo durante a mira, o afastamento dos adversários e toda a animação de arremesso — impedindo que inclinar o analógico para dentro faça o jogador invadir o campo antes de soltar a bola.
  - Exigida chegada real atrás da linha na etapa `LevandoBola` e adicionada janela curta de tolerância (`throwInGraceUntil`) ao lançar a bola para dentro do campo, evitando saída lateral falsa no instante do arremesso.
- **Limpeza da movimentação e animações Mixamo gratuitas para goleiros (`CraquezSetup.cs`, `GoalkeeperAI.cs`, `GoalkeeperLocomotion.cs`):**
  - Removido o componente legado `GoalkeeperLocomotion` que criava um segundo `Animator` vazio na raiz do goleiro, sequestrava os parâmetros `Lateral`/`Forward` e tentava aplicar IK em `LateUpdate` — o que deixava o goleiro deslizando congelado sem mexer as mãos.
  - `CreateKeeperController()` agora prioriza os 19 clipes gratuitos de captura de movimento do Mixamo em `Assets/Craquez/Animations/Goleiro/*.fbx` (`GK_Pronto`, `GK_DeslocarEsq`, `GK_DeslocarDir`, `GK_Andar`, `GK_Correr`, `GK_Recuar`, `GK_Mergulho`, `GK_Salto`, `GK_Defesa`, `GK_Soco`, `GK_Levantar`, `GK_Lancar`, `GK_Chutao` etc.), com braços e mãos livres e naturais.
  - `GoalkeeperAI` agora seleciona explicitamente o `Animator` Humanoid do filho `Modelo`, dirige diretamente a BlendTree 2D (`Locomocao`) e aplica IK suave nas luvas tanto nos mergulhos/saltos quanto nos encaixes em pé (`GK_Defesa`).
- **Remoção do ruído incômodo de fundo (`ProceduralAudio.cs`, `WeatherSystem.cs`):**
  - Removidos o loop e as rajadas de ruído branco filtrado que simulavam torcida (`CrowdSample`, `CheerSample`, `FonteTorcida`, `FonteTorcidaReacao`), mantendo o áudio da partida limpo (apito, chute, trave, rede, quique e clima).
  - Zerado o chiado residual de vento no clima ensolarado (`Clima.Sol`: `windVolume = 0`).

## [1.19.0] — 2026-12-17

- **Correção definitiva do sumiço de jogadores, goleiros e árbitros em campo (`KitFactory.cs`, `MatchData.cs`, `MatchSession.cs`, `AppFlow.cs`):**
  - `KitFactory.Uniforme` criava a textura de uniforme com mipmaps (`mipChain = true`) e chamava `LoadRawTextureData(px)` com apenas os bytes do mip 0, disparando `UnityException: LoadRawTextureData: not enough data provided` logo no primeiro goleiro em `MatchSession.Begin()` — abortando o spawn de todos os jogadores de linha, do time adversário e dos 3 árbitros depois de ocultar os objetos de treino. Substituído por `SetPixelData(px, 0)` + `Apply(true, true)` com fallback seguro em `try/catch`.
  - Corrigida a formação `3-5-2` em `Formacoes.Get()`, que possuía 12 slots de linha em vez de 10 e causava `IndexOutOfRangeException` em `nums[i]` ao escalar os jogadores; adicionado guarda de índice em `MatchSession.SpawnTeam` e recuperação segura em `AppFlow.StartMatch()` / `JogarProximaDaCompeticao()`.
- **Correção dos menus que ocultavam o botão "INICIAR JOGO-TREINO" e sobrepunham opções (`AppFlow.cs`):**
  - Na tela **Jogo-Treino (`DrawPartida`)**, a coluna esquerda tinha 11 linhas somando mais de 1188 px em 1080p, empurrando os botões **INICIAR JOGO-TREINO** e **VOLTAR** para fora da tela (`y > 1080`). As opções foram redistribuídas em duas colunas equilibradas (8 na esquerda, 9 na direita com seção **EXIBIÇÃO**) e a altura das linhas agora se ajusta dinamicamente (`FitTwoColumnRows`) ao espaço acima da barra fixa de botões.
  - Na tela **Configurações (`DrawConfig`)**, o mesmo ajuste dinâmico impede que as 10 linhas por coluna invadam o botão **VOLTAR** ou saiam da tela; adicionada seção **TÁTICA (AJUSTE)** na coluna direita.
  - Ajustados também `DrawPrincipal`, `DrawCard`, `DrawSettingRow` e `DrawPausa` para manter espaçamento proporcional sem sobrepor o rodapé em qualquer resolução.

## [1.18.0] — 2026-12-16

- **Correção do botão "INICIAR" sumindo (`AppFlow.cs`, `MatchSession.cs`):** a conversão de enum `Formacao` para string estava quebrada (`_352` → "3-52" em vez de "3-5-2"), fazendo com que formações novas caíssem no fallback 4-4-2 e, em alguns casos, o botão não era renderizado. Adicionado `GameSettings.FormacaoParaString()` com mapeamento correto para todas as 7 formações.
- **Correção dos jogadores sumindo do campo (`MatchData.cs`):** adicionadas as 4 formações faltantes (3-5-2, 5-3-2, 4-5-1, 3-4-3) em `Formacoes.Get()` e `Formacoes.Numeros()` com slots posicionais e números de camisa apropriados.
- **Melhoria no fallback de elenco (`MatchSession.cs`):** `PegarDoElenco` agora tem 3 níveis de fallback (posição exata → qualquer fora-de-campo → ignora lesão/suspensão se elenco todo indisponível) + inicialização defensiva de `elencoUsado`.

## [1.17.0] — 2026-12-16

- **Correção do sumiço de jogadores/árbitros em campo (`MatchSession.cs`):** adicionado fallback robusto em `PegarDoElenco` para garantir que sempre haja jogadores escalados, mesmo quando todo o elenco está indisponível (lesionados/suspensos). Inicialização defensiva de `elencoUsado`.
- **Correção de botões sobrepostos nos menus (`AppFlow.cs`):**
  - Distribuição balanceada dos parâmetros táticos entre as duas colunas na tela Config (Formação/Estilo/Pressão na coluna 0; Linha Defensiva/Largura/Verticalidade na coluna 1).
  - Aumento da altura das linhas (`rowH`: 72→84 em Config, 66→78 em Partida) e do espaçamento vertical (`rowGap`: 10→14 / 8→12) para eliminar sobreposição visual e de hit-test.

## [1.16.0] — 2026-12-15

- **Correções críticas de estabilidade (auditoria de código):**
  - `ParticleEffectsManager.cs`: corrigido `Destroy(this)` → `Destroy(gameObject)` que impedia limpeza de instâncias duplicadas.
  - Singletons agora protegem contra duplicatas: `BallPhysics`, `ProceduralAudio`, `WeatherSystem`, `PuddleField`, `MatchSession`, `AppUpdater` ganharam verificação `if (Instance != null) Destroy(gameObject)` no `Awake()`.
  - `GoalkeeperAI.cs`: removido código morto (`FindPlayer`/`FindAnyPlayer` nunca chamados).

## [1.15.0] — 2026-12-14

- Na competição, cartões (3 amarelos ou vermelho = suspensão), lesões e cansaço acumulam entre os jogos do seu clube; desfalques não são escalados e aparecem na tela da competição.

- Modo Campeonato (8 clubes, pontos corridos) e Copa (16 clubes, mata-mata com pênaltis), com tabela e progresso salvos. Menu "Campeonato / Copa".

- Uniformes dos 32 clubes: camisa, calção e meião recoloridos em tempo de execução (padrões liso, listras, metades, faixa, diagonal e quadriculado), com cor de goleiro que não confunde com os times.
- Escudos procedurais por clube, na camisa e no placar.

- **Dificuldade fina e IA adaptativa (`DifficultyProfile`, `AdaptiveAI`, `MatchSession`, `GameSettings`, `AppFlow`):** novos níveis **Lendário** e **Ajustável** (slider 0–10) além de Amador/Profissional/Lenda. A IA adversária observa o estilo do usuário (bolas longas, jogo pelas pontas, posse, chutes de longe) e ajusta pressão, linha defensiva e largura a cada 45 s, com intensidade conforme o nível.
- **VAR (`VarReview`, `MatchSession`, `GameSettings`, `AppFlow`):** faltas que o árbitro não viu ficam registradas. Se o time que marcou cometeu uma delas nos 12 s anteriores, o gol é **anulado** e o adversário cobra a falta. Pênaltis e vermelhos diretos não vistos são revistos em ~2,5 s. Opção **VAR** ligável no menu do jogo-treino.
- **Habilidades por jogador e chutes especiais (`PlayerSkills`, `MatchPlayer`, `PlayerController`):** cada jogador ganha habilidades derivadas dos atributos (Trivela, Chapéu, Bomba, Voleio, Frieza, Fintas), mostradas no HUD. A IA (sem mensagens na tela) usa **trivela** (efeito maior), **chapéu** (goleiro adiantado), **bomba** (longe, mais potente) e **frieza** (rasteiro preciso no 1x1).
- **TeamData e 32 clubes (`Core/TeamData`, `TeamCatalog`, `SquadGenerator`, `KitChooser`, `NameBank`, `TeamBridge`, `MatchSession`, `AppFlow`):** catálogo de 32 clubes fictícios, cada um com nome, cidade, perfil de jogo (ofensivo, defensivo, posse, contra-ataque, físico, técnico, velocista), formação, tática, nível, desenho de uniforme (casa e reserva), cores de goleiro e escudo. Cada clube tem elenco fixo (nomes por região, atributos e mentalidade próprios, craques). A tela do Jogo-Treino ganhou **Seu clube**, **Adversário** (ou sorteado) e **Mando de campo**. O uniforme escolhido evita confusão de cores entre os times.
- **Testes automatizados (`tests/Craquez.Tests`, `.github/workflows/testes.yml`):** lógica pura em `Assets/Craquez/Scripts/Runtime/Core` (sem `UnityEngine`) testada com xunit via `dotnet test`.

## [1.14.0] — 2026-12-09

- **Sistema de manutenção tática completo nas configurações (`GameSettings.cs`, `AppFlow.cs`, `MatchSession.cs`):**
  - Nova seção **TÁTICA** no menu Configurações e no preparar partida com 7 formações disponíveis: 4-4-2, 4-3-3, 4-2-3-1, 3-5-2, 5-3-2, 4-5-1, 3-4-3.
  - 5 estilos de jogo pré-definidos: Balanceado, Posse de bola, Contra-ataque, Pressão alta, Defensivo — cada um ajusta automaticamente pressão, linha defensiva, largura e verticalidade.
  - Parâmetros táticos individuais ajustáveis (0-100%): Pressão, Linha Defensiva, Largura, Verticalidade — salvos no `PlayerPrefs` e aplicados ao time do usuário.
  - Integração total com `MatchSession.Begin`: a formação e o estilo escolhidos definem os slots posicionais e os parâmetros táticos do time controlado pelo jogador.

- **Correções e melhorias no Android/Windows build (`Packages/manifest.json`):**
  - Módulos nativos da Unity 2022.3 restaurados no manifest (áudio, animação, partículas, vídeo, física, UI, UnityWebRequest, AI, AndroidJNI, etc.) para builds Android funcionais.
  - Removidos assets URP 17 incompatíveis (`UniversalRenderPipelineGlobalSettings.asset`, `DefaultVolumeProfile.asset`) que causavam erros no URP 14.
  - Workflow `android-release.yml` e `windows-release.yml` com `unityVersion: 2022.3.60f1` explícito.

## [1.13.1] — 2026-12-09

- **Correção dos builds Android e Windows no Unity 2022.3 LTS:**
  - `Packages/manifest.json`: restaurados os módulos nativos da Unity compatíveis com o 2022.3 (física, áudio, vídeo, animação, `director`/Playables, UnityWebRequest, AndroidJNI, UI etc.), removidos indevidamente no commit anterior; mantidos URP 14.0.11, Input System 1.6.3 e uGUI 1.0.0.
  - Removidos `Assets/UniversalRenderPipelineGlobalSettings.asset` e `Assets/DefaultVolumeProfile.asset`, gerados pelo URP 17 (Unity 6) e incompatíveis com o URP 14; o URP 14 recria seus próprios arquivos. Limpa a referência a eles em `ProjectSettings/GraphicsSettings.asset`.
  - `android-release.yml`: `unityVersion: 2022.3.60f1` explícito, igual ao workflow do Windows.
  - `GoalkeeperAI.cs`: indentação de `FindAnyPlayer()`.

## [1.11.0] — 2026-12-07

- **Remoção do quadrado branco em volta da bola (`BallPhysics.cs`):** removidos os planos horizontais gerados em tempo de execução (`SombraBola` / `MarcadorBola`), cujo *fallback* para `Sprites/Default` nos builds finais renderizava um quadrado branco opaco acompanhando a bola; mantida a sombra circular suave nativa do URP projetada pela própria esfera da bola.
- **Redefinição integral das malhas, esqueletos e animações de jogadores e goleiros (`Jogador.fbx`, `Goleiro.fbx`, `ajustar_uniformes.py`, `corrigir_esqueletos_malhas.py`):**
  - Malhas reconstruídas a partir das UVs PBR originais intactas, com **relevo geométrico 3D físico** esculpido nas bainhas da camisa (+3,8 mm), barra do calção (+4,2 mm), dobra superior dos meiões (+3,2 mm) e punhos das mangas (+2,8 mm), eliminando o aspecto liso de roupa colada na pele.
  - Esqueletos Mixamo Humanoid de 25 ossos simetrizados (`< 0,01 mm`), pré-flexão patelar anatômica sem hiperextensão, costura do pescoço selada (`0,00 mm`) e reexportação 1:1 de todos os clipes nativos de linha (19 clipes em `Animations/Jogador/Jogadas/`) e de goleiro (21 clipes em `Animations/Goleiro/Jogadas/`).
- **Animações e esqueletos dos goleiros 100% ativos e responsivos (`CraquezSetup.cs`, `GoalkeeperAI.cs`, `tools/blender/gkanim`):**
  - Importação síncrona garantida dos `Avatar` Humanoid de `Jogador.fbx` e `Goleiro.fbx` antes de `LinkClipAvatars()` (inclusive em *batchmode* no CI), vinculando todos os 21 estados do `CreateKeeperController` aos clipes nativos 1:1 sobre o `Rig` de `Goleiro.fbx`.
  - Postura base (`GK_Pronto` / `GK_Parado`) refeita com transferência rítmica de peso e luvas vivas, passadas laterais (`GK_DeslocarEsq` / `GK_DeslocarDir`) com elevação real dos pés e limiares do BlendTree 2D reduzidos (`±1,35 m/s`) para resposta imediata no arco do gol.
- **Uniformes PBR compostos sobre os assets 3D originais do Meshy (`tools/uniformes.py`, `Jogador_Normal.png`, `Goleiro_Normal.png`, `*_MetallicSmoothness.png`):**
  - Extração das dobras fotográficas reais de tecido, sombras de contato (AO sob camisa, calção, mangas e meiões), acolchoamento real e luvas com palma de látex de `Goleiro_Albedo.png` e chuteiras 3D com cadarços/costuras/travas de `Jogador_Albedo.png`.
  - Novos mapas `Jogador_MetallicSmoothness` e `Goleiro_MetallicSmoothness` (2048×2048) com rugosidade fosca real de tecido esportivo (`smoothness 0,16–0,19`) versus semi-brilho no couro das chuteiras e látex das luvas (`0,52–0,60`), somados ao degrau tangente das bainhas nos *normal maps*.
- **Redes das traves restauradas em todas as câmeras (`tools/gen_textures.py`, `Rede.png`, `CraquezImportSettings.cs`, `CraquezSetup.cs`):** textura `Rede.png` elevada para **512×512** com cordões trançados brancos, nós nas junções e RGB branco puro em toda a área transparente, combinada com `mipMapsPreserveCoverage = true`, `_Cutoff = 0,22` e `_AlphaToMask = 0` para que as redes jamais desapareçam nos mipmaps das câmeras panorâmicas.
- **Transições completas de busca e coleta da bola nas bolas paradas (`MatchSession.cs`, `MatchSession.Tactics.cs`, `MatchPlayer.cs`, `GoalkeeperAI.cs`, `PegarBola.fbx`, `ColocarBola.fbx`, `GK_PegarBola.fbx`, `GK_PosicionarBola.fbx`):** em **tiro de meta**, **escanteio** e **lateral**, a bola permanece desacelerando onde saiu e o cobrador (goleiro ou jogador de linha) corre atrás dela, abaixa-se para pegá-la com as mãos, leva-a até o local regulamentar e a deposita na grama (recuando para bater com os pés no tiro de meta/escanteio) ou posiciona-se na linha lateral segurando-a com as duas mãos para o arremesso (com opção de avanço rápido ao pressionar passe/chute).

## [1.10.0] — 2026-12-06

- **Correção definitiva do sumiço da bola e visibilidade em campo (`BallPhysics`, `PitchBuilder`, `MatchSession`, `TrainingSession`):** adicionados sanitizadores `IsFinite`/`SanitizePos`/`SanitizeVel` contra velocidades/posições inválidas (`NaN`/`Infinity`), liberação automática de posse órfã ou cinemática caso o portador seja desativado, elevação das barreiras invisíveis de alambrado de 6 m para **36 m** com colisor de teto em `y = 36,5 m`, *watchdog* de recuperação na partida e no treino, **sombra projetada + anel localizador de solo dinâmico (`SombraBola` / `MarcadorBola`)** sob a bola e seta indicadora de borda de tela (`BOLA`) quando fora do enquadramento em câmeras fechadas.
- **Regras atuais da IFAB aplicadas com rigor e novas animações nativas (`GoalkeeperAI`, `MatchSession`, `Lateral.fbx`, `GK_TiroDeMeta.fbx`):**
  - **Saída de bola no centro (Regra 8):** todos os atletas exceto o cobrador permanecem obrigatoriamente na própria metade do campo e fora do círculo central de **9,15 m** (incluindo saídas pós-gol e bloqueio físico contra invasão pelo jogador controlado antes do toque inicial).
  - **Tiro de meta exclusivamente com os pés (Regra 16):** corrigido o bug em `GoalkeeperAI.FixedUpdate` onde o goleiro interceptava e agarrava com as mãos o próprio tiro de meta 1 quadro após o chute; gerado clipe nativo `GK_TiroDeMeta.fbx` (corrida curta de aproximação e batida rasteira/longa com a bola imóvel na grama e mãos livres ao lado do corpo) com `forbidHands = true` e janela de imunidade pós-chute.
  - **Arremesso lateral com as duas mãos sobre a cabeça (Regra 15):** gerado clipe nativo `Lateral.fbx` com ambos os pés apoiados na linha lateral, bola presa entre `LeftPalmCenter` e `RightPalmCenter` passando atrás da nuca e lançamento balístico preciso (curto ou longo) para companheiros que se aproximam abrindo linha de passe.
- **Passes assistidos entre companheiros e novo layout ergonômico de controles em tela (`TouchControls`, `MatchSession`):**
  - Assistência direcional estilo eFootball aprimorada (`HumanExecutePass`): avaliação combinada de alinhamento ao analógico, distância ideal conforme a força carregada, desmarcação e risco de interceptação (`LaneRisk`), com trava anti-recuo excessivo ao goleiro adversário nos passes em profundidade.
  - Botões de toque redesenhados em **losango simétrico estilo gamepad** ancorado à `Screen.safeArea`, com zero sobreposição entre áreas de toque, separação garantida do minimapa central mesmo no tamanho `Grande`, pratos translúcidos de alto contraste, sub-rótulos explícitos de deslize (`▲ CRUZAR`, `▼ COLOCADO`, `▲ CAVADINHA`, `▼ CARRINHO`, `▲ CERCAR`, `▲ GOLEIRO`) e distinção limpa na defesa entre **Bote em pé** (toque) e **Carrinho** (deslizar p/ baixo).
- **Zoom ampliado nas câmeras abertas (`CameraRig`):** aproximação e FOV recalibrados em `Estádio Panorâmica` (`FOV 30,5°–39°`, pan horizontal fluido até ambas as grandes áreas sem obstrução pela cobertura do estádio), `Estádio Próxima` (`FOV 26°–33,5°`), `Transmissão TV` (`FOV 24,5°–27,5°`), `Lateral Próxima` (`FOV 44°–54°`) e `Aérea` (`FOV 39°`), destacando os atletas, uniformes e a bola sem perder a leitura tática dos dois lados.
- **Texturas PBR em alta definição, uniformes com escudos/trama e nitidez URP (`tools/uniformes.py`, `tools/gen_textures.py`, `CraquezSetup`, `CraquezImportSettings`, `GameSettings`):** uniformes regenerados com micro-trama *jacquard dry-fit*, escudos bordados no peito esquerdo, marca esportiva no peito direito, gola/punhos canelados, costuras *raglan* e meiões canelados; gramado elevado para **2048×2048** (`anisoLevel = 16`); novos mapas PBR 1024×1024 da bola (`Bola_Normal` com sulcos de gomos + `Bola_MetallicSmoothness`); **MSAA 4x + FXAA**, 4 cascatas de sombra até 88 m e filtragem anisotrópica ativa.

## [1.9.15] — 2026-12-02

- **Câmera: primeira pessoa removida e zoom ampliado nas câmeras wide (`CameraRig.cs`):**
  - Removido modo `VisaoJogador` (primeira pessoa) dos ciclos de câmera disponíveis
  - **Estádio Panorâmica:** FOV reduzido de 41-54° para **35-45°** (zoom +15%)
  - **Estádio Próxima:** FOV reduzido de 48-62° para **42-54°** (zoom +12%)
  - Case `VisaoJogador` removido do switch `Desired()` para limpeza de código

- **Controles de tela: layout redefinido e funcionamento corrigido (`TouchControls.cs`):**
  - **Posicionamento dos botões otimizado:** CHUTE (0.15, 0.17), PASSE (0.40, 0.19), ENFIADA (0.27, 0.40), CORRER (0.11, 0.43) — melhor ergonomia para polegar direito
  - **Raio dos botões aumentado:** 0.088-0.10 (era 0.084-0.095) — hitboxes maiores para melhor responsividade
  - **Threshold de swipe reduzido:** 0.038 (era 0.042) — gestos mais sensíveis e confiáveis
  - **Hitbox dos botões expandida:** 1.6x raio (era 1.5x) — detecção de toque mais permissiva
  - **Área do analógico ajustada:** limite X 0.48 (era 0.50), limite Y 0.80 (era 0.82) — evita conflito com botões
  - **Covers() atualizado:** usa mesmo multiplicador 1.6x para consistência

## [1.9.14] — 2026-12-02

- **Correções de compilação (build Windows/Android):**
  - `GoalkeeperAI.cs`: adicionada propriedade pública `RepoTarget` para expor `repoTarget` ao `MatchSession` (corrige CS0122).
  - `MatchSession.cs` (`GoalKickWithSpacing`): usa `gk.RepoTarget` em vez de `gk.repoTarget`.
  - `MatchSession.cs` (`HandleUserKeeperDistribution`): removida variável não utilizada `gkLongKick` (warning).
  - `FaceShapes.cs`: removida variável não utilizada `wh` na geração de geometrias faciais (warning).

## [1.9.13] — 2026-12-02

- **Correções de compilação (build Android/Windows):**
  - `MatchSession.cs`: corrigidos conflitos de escopo de variáveis (CS0136) em `HandleUserKeeperDistribution` e `UpdateRestart` — variáveis `longKick`, `best`, `bestSc`, `target`, `humanTaker` renomeadas nos blocos de tiro de meta para evitar redeclaração no mesmo método.
  - `MatchSession.cs` (`GoalKickWithSpacing`): corrigido acesso inválido a `tk.gk`/`r.gk` → agora usa `tk.time.goleiro` (GoalkeeperAI do time).
  - `GoalkeeperAI.cs`: `FieldDirection()` e `RepoSpeed()` tornados `public` para serem acessíveis desde `MatchSession.cs` (CS0122, CS1061).

## [1.9.12] — 2026-11-29

- **Regras do futebol corrigidas (`MatchSession.cs`, `GoalkeeperAI.cs`):**
  - **Tiro de meta (Regra 16 IFAB):** goleiro agora cobra **apenas com os pés** (chutão), não mais com as mãos. Corrigido `HandleUserKeeperDistribution` para bloquear arremessos manuais durante tiro de meta (`isGoalKick = true`).
  - **Espaçamento regulamentar em todos os reinícios:** adicionado `EnforceRestartSpacing` coroutine que força adversários a respeitarem as distâncias antes da bola estar em jogo:
    - **Lateral (Regra 15):** 2 m do ponto de cobrança
    - **Escanteio (Regra 17):** 9,15 m (fora da área)
    - **Tiro de meta (Regra 16):** adversários FORA da grande área até a bola ser chutada
    - **Falta (Regra 13):** 9,15 m (barreira)
  - **UpdateRestart refatorado:** tratamento dedicado para tiro de meta humano (aguarda comando do usuário com timeout de 6s) e IA (cobra em ~1,5s).
  - **ThrowIn e CornerKickHuman/GoalKickHuman:** agora usam `EnforceRestartSpacing` antes de executar a cobrança.

## [1.9.11] — 2026-11-29

- **Controles de tela aprimorados (`TouchControls.cs`):** layout ergonômico otimizado baseado em zonas de alcance do polegar (thumb reach zones).
  - **Posicionamento dos botões recalibrado:** CHUTE (0.16, 0.18), PASSE (0.38, 0.20), ENFIADA (0.28, 0.39), CORRER (0.12, 0.42) — distâncias mais naturais para o polegar direito.
  - **Analógico reposicionado:** origem mais baixa (0.22, 0.22) para melhor alcance do polegar esquerdo.
  - **Feedback visual completo:** hover state nos botões (brilho sutil ao aproximar o dedo), animação de pressão mais fluida, sombra projetada dinâmica.
  - **Indicadores de gesto animados:** setas ▲/▼ com pulso suave quando o botão não está pressionado; feedback visual imediato durante swipe ativo.
  - **Suporte responsivo a tablets:** escala automática +10% em dispositivos com aspect ratio < 1.6 (tablets).
  - **Área de toque expandida:** hitbox dos botões aumentada (1.45x → 1.5x raio), analógico com zona de ativação até 50% da largura da tela.
  - **Pulse de toque duplo:** anéis amarelos animados no botão CORRER ao detectar double-tap (finta/adiantada).
  - **Estilo visual refinado:** highlight superior, anel interno sutil, sombra do texto para melhor legibilidade.

## [1.9.10] — 2026-11-29

- **Correção de compilação (`PuddleField.cs`, `BallPhysics.cs`):** adicionado `Molhada = 1` ao enum `Superficie` (Grama=0, Molhada=1, Encharcado=2, Poça=3) — o `BallPhysics.cs` já referenciava `Superficie.Molhada` para a superfície molhada (atrito reduzido 0.015, slide 0.8x, damping exp(-0.05)), mas o enum não continha esse valor, causando erro CS0117 no build Android.

## [1.9.9] — 2026-11-29

- **Goleiros: tempo de reação e animações corrigidos (`GoalkeeperAI.cs`):**
  - **Salto no momento certo:** removido o adiantamento excessivo (`t - 0.56s`) em chutes de longa distância — o goleiro agora reage puramente pelo tempo de reflexo (0.14–0.22s) e inicia o mergulho no máximo 0.10s antes da chegada da bola (era 0.14s), sincronizando a janela de extensão máxima da animação (0.35–0.45) com o impacto real.
  - **Quadrantes ajustados aos comentários:** limite "perto do corpo" corrigido de 0.42m para **0.60m** (conforme documentação); GK_FootSave (carrinho) restrito a bolas **muito rasteiras** (< 0.35m) e muito próximas (< 0.60m lateral) — evita "defesa com os pés" durante mergulhos que devem ser de mãos.
  - **Velocidade da animação de mergulho:** fórmula ajustada para usar o centro da janela (0.40 normalized) em vez de 0.42, alinhando melhor a extensão máxima com o TimeToImpact.
  - **Colisão com os pés reduzida:** raio de detecção dos pés no FixedUpdate diminuído (0.26m → 0.22m + raio da bola) para priorizar interceptação de luvas/tronco sobre bloqueios acidentais de pé.

## [1.9.8] — 2026-11-29

- **Física da bola aprimorada (`BallPhysics.cs`):** atrito de rolamento e deslizamento por tipo de superfície (Grama, Molhada, Encharcado, Poça) com parâmetros dedicados; damping angular no ar e no chão ajustado por superfície; transição suave para rolamento puro sem "travamento" repentino.
- **Condução e drible mais responsivos (`PlayerController.cs`):** distância de condução (leadDist) reduzida para bola mais colada aos pés; cadência de toque adaptativa (sprint 0,25s / trote 0,22s) com variação natural ±4%; impulso do toque (touchPush) aumentado; Sharp Touch (Adiantada) mais explosiva; guia entre toques mais ágil.
- **Passes mais precisos e naturais (`PlayerController.cs` - `ComputePass`):** passe rasteiro com backspin leve para manter a bola no chão; velocidade-alvo por distância com curva de aceleração natural; cruzamento tenso (whipped) com mais curva lateral e topspin; lançamento/passe alto com trajetória mais realista; erro direcional e de distância reduzidos.
- **Controles estilo PlayStation / eFootball analógicos (`InputBridge.cs`):**
  - Sprint progressivo (R2/RT): eixo analógico `SprintAxis` (0..1) para velocidade variável entre trote e sprint máximo.
  - Cercar/Jockey progressivo (L2/LT): eixo analógico `MatchUpAxis` (0..1) para intensidade variável do match-up defensivo.
  - Dead zones refinadas: analógico esquerdo 0,12 / direito 0,16; gatilhos 0,30 (ativação) / 0,75 (sprint total).
  - Curva de resposta exponencial suave (pow 1,15) no movimento para controle mais natural.
  - Novos glifos dinâmicos por tipo de controle (DualSense, DualShock, Xbox, Switch Pro, genérico).
- **Jockey defensivo com intensidade variável (`PlayerController.cs`):** velocidade lateral proporcional à pressão no L2/LT (40%–78% do jogSpeed); aceleração e taxa de rotação (até 720°/s) escaladas pela intensidade; virada instantânea para acompanhar o atacante.

## [1.9.7] — 2026-11-28

- **Correção de build Android (`ProjectSettings.asset`):** `AndroidTargetSdkVersion` corrigido de `0` (inválido) para `34` — resolvendo falha do Gradle na linha 6 do `build.gradle` gerado.

## [1.9.6] — 2026-11-28

- **Correção de compilação (`FaceShapes.cs`):** corrigido erro CS0619 — `GetEntityId()` retorna `EntityId` struct, não `int`; dicionário de cache por jogador agora usa `EntityId` diretamente como chave.

## [1.9.5] — 2026-11-28

- **Correção de compilação (`FaceShapes.cs`):** corrigidos erros CS0619 (GetInstanceID obsoleto → GetEntityId) e CS0103 (variável `frame` fora de escopo) que impediam o build no Unity 6 batchmode.

## [1.9.4] — 2026-11-28

- **Correção de build (1.9.3 falhou com erro de compilação):** adicionado fallback JPG→PNG em `tools/uniformes.py` para referências de textura ausentes; ajustes defensivos em `TouchControls.cs` e `CameraRig.cs` para garantir compilação limpa no Unity batchmode. Nenhuma mudança de funcionalidade — apenas robustez do build.

## [1.9.3] — 2026-11-28

- **Controles de tela unificados (`TouchControls.cs`):** layout único eFootball com **os mesmos botões tanto com a bola quanto sem a bola**:
  - **Com a bola (Ataque):** CHUTE (inf. dir) | PASSE (esq) | ENFIADA (topo) | CORRER (dir/topo)
  - **Sem a bola (Defesa):** BOTE/PRESSÃO (inf. dir) | PRESSÃO/CERCAR (esq) | TROCAR (topo) | CORRER (dir/topo)
  - Gestos mantidos: deslizar p/ cima no CHUTE = CAVADINHA (ataque) / SAÍDA GOLEIRO (defesa); deslizar p/ baixo = COLOCADO; deslizar p/ cima no PASSE = CRUZAR/ALTO (ataque) / CERCAR (defesa); deslizar p/ cima na ENFIADA = COBERTURA; toque duplo em CORRER = ADIANTADA/FINTA.
- **Câmera Estádio renomeada e nova versão próxima (`CameraRig.cs`):**
  - `Estadio` → **Estádio Panorâmica** (remove referências EA FC / eFootball, nome próprio)
  - Nova `EstadioProximo` (**Estádio Próxima**): mesma tribuna central, mas mais baixa (16–18 m) e mais perto do campo (distância lateral ~10–12 m), FOV 48–62° → visão tática com mais detalhes dos jogadores.
  - Nomes padronizados em PT-BR: "Atrás do Atacante", "Dinâmica (baixa)", "Transmissão TV", "Lateral Próxima (2 lados)", "Aérea", "Atrás do Gol", "Goleiro", "Visão do Jogador", "Comemoração".
- **Revisão de física (`BallPhysics.cs`, `PlayerController.cs`, `GoalkeeperAI.cs`):**
  - Contato jogador-jogador: separação por cápsulas com massa real, troca de momentum bilateral (choque parcialmente inelástico), tratamento de jogador caído (desvio suave sem empurrar), notificação de trombada (`OnBodyContact`).
  - Defesas do goleiro: esfera de interceptação das luvas (CCD segment-sphere + palmas individuais + tronco/pés), seleção automática de quadrante (GK_Catch, GK_FootSave, Dive_Low/Mid/High, GK_Salto/GK_Soco), encaixe no GK_CatchSocket com quality dinâmica (distância, stretch, umidade, rotação da bola), espalmada direcionada para laterais/linha de fundo (nunca centro da área), redução de energia 50–70%, regra dos 8 s e recuo com pé (forbidHands).

## [1.9.2] — 2026-11-28

- **Geometrias de cabeça únicas por jogador (`FaceShapes.cs`):** cada atleta agora recebe uma geometria base procedural única (faceWidth ±6%, faceHeight ±5%, chinDepth ±2 cm, noseScale ±7,5%, cheekFullness ±3%, jawAngle ±4%, foreheadDepth ±1,5%, earAngle ±5%) combinada com os 9 blend shapes de traços faciais existentes → variação visual massiva sem necessidade de múltiplos FBXs.
- **Qualidade dos uniformes elevada (`uniformes.py`, `ajustar_uniformes.py`):**
  - Resolução das texturas de uniforme: **2048 → 4096** (4× mais pixels)
  - Formato de saída: **JPG → PNG** (sem perdas, sem artefatos de compressão)
  - Resolução dos visuais (Resources/Visuais): **1024 → 2048** (2× mais qualidade)
  - Remapeamento UV automático via **Smart UV Project** após ajustes de malha (ângulo 66°, margem 0.02, peso de área 0.5) → bordas limpas, sem estiramento
  - Referências de textura convertidas para PNG sem perdas
- **Referências em `tools/uniformes_ref/`:** `A_Casa_ref.jpg` e `Tecido_Fabric026_NormalGL.jpg` convertidos para PNG (conversão manual necessária para builds).

## [1.9.1] — 2026-11-28

- **Correção de erros de compilação em `PlayerController`:** adicionados os campos ausentes `fallStartedAt`, `hurtGetUpAt`, `staggerUntil` e `freadaCooldown` (referenciados em `Teleport()`, `Update()`, `Fall()`, `Stagger()` e na propriedade `Staggered`); removidas declarações duplicadas desses campos no final e no meio da classe que causariam erro `CS0101` ("already defines a member called..."). O código agora compila sem erros.

## [1.9.0] — 2026-11-26

- **Fim definitivo dos passes/chutes automáticos no time do usuário (zero bots na posse humana):** corrigida a condição de corrida entre `FixedUpdate` (`ArbitratePossession` -> `GainPossession`) e `Update` onde o companheiro recém-acionado executava `MatchPlayer.OnBall` por 1 quadro antes de `UpdateAutoSwitch` transferir o controle, disparando passes/chutes da IA e ignorando os comandos do jogador; bloqueada qualquer ação autônoma em `MatchPlayer.OnBall` para atletas do `UserTeam`, transferência imediata de cursor sem bloqueio de botões (`SetHuman(p, false)`) no ato do domínio e na saída do passe para o receptor, domínio aéreo amortecido nos pés em `CheckHeaders` (cabeceando apenas sob comando de passe/chute do usuário), reposição manual do goleiro do usuário (mãos e tiro de meta) e remoção do *timeout* de cobrança automática pela IA nas bolas paradas do time do usuário.
- **Controles oficiais estilo eFootball e remoção das mensagens `COM A BOLA` / `SEM A BOLA`:** retirado integralmente o quadro lateral `COM A BOLA` / `SEM A BOLA` da tela de partida (`MatchSession.Hud`); implementado o mapeamento padrão **eFootball** para Gamepad (PlayStation, Xbox, Switch), Teclado e Mobile Clássico de 4 botões em diamante com gestos de deslizar (`TouchControls`, `InputBridge`, `GameSettings`):
  - **Ataque:** `✕`/`A` Passe Rasteiro com barra de força, `△`/`Y` Passe em Profundidade no espaço (`L1+△` / deslizar p/ cima = Profundidade por Cobertura), `○`/`B` Passe Alto e Cruzamento com curva na ala, `□`/`X` Chute (`R1+□` / deslizar p/ baixo = Chute Colocado; `L1+□` / deslizar p/ cima = Cavadinha), `R2`/`RT` Correr (*Dash*, toque duplo = Adiantada), `R1`/`RB` Finta/Controle Fino (mantida opção `Alternativo` em Configurações trocando `□` e `○`).
  - **Defesa:** `✕`/`A` segurado = **Pressão** (aproxima e dá o bote no alcance), `L2`/`LT` = **Cercar (*Match-up*)**, `□`/`X` = Bote em pé, `○`/`B` = Carrinho, `L1`/`LB` = Trocar Cursor e `△`/`Y` segurado = **Saída do Goleiro (*GK Rush*)**.
- **Correção completa de todos os esqueletos e malhas (`Jogador.fbx`, `Goleiro.fbx` e `PlayerLook`):** corrigida a hiperextensão posterior dos joelhos (*genu recurvatum*) posicionando `LeftLeg`/`RightLeg` com pré-flexão patelar anatômica anterior (estabilizando o IK 2-ossos do `FootGrounder` e o retarget Humanoid); conectada e simetrizada a cadeia vertebral/membros/dedos sem torção de *roll*; removidas todas as faces internas *non-manifold*; eliminado 100% do vazamento cruzado de pesos `Left <-> Right` (522 vértices no `Jogador` e 94 no `Goleiro` que repuxavam o calção entre as pernas na corrida/chute); selada em `0,000 mm` a costura do pescoço entre `Cabeca` e `Body` com pesos casados (`Neck` + `Spine2`) e escala uniforme no colarinho (`tools/blender/corrigir_esqueletos_malhas.py`).
- **Física de domínio orientado, condução sincronizada e animações nativas de passe (`PasseCurto` e `PasseLongo`):** unificada a física de recepção e condução em `PlayerController.FixedUpdate` e `MatchSession.ArbitratePossession`, eliminando o efeito elástico entre escritores concorrentes de velocidade; implementados **domínio orientado** na direção do analógico e condução cadenciada com rolamento físico real na grama; geradas animações nativas `PasseCurto.fbx` (toque rápido de chapa em ~0,14 s sem travar a passada), `PasseLongo.fbx` (lançamento/cruzamento batido) e `DominioCurto.fbx` sobre o esqueleto corrigido do `Jogador.fbx`.
- **Física, ações proativas e 16 animações nativas dos goleiros (`GoalkeeperAI` e `Goleiro/Jogadas`):** geradas 16 animações nativas diretamente sobre o esqueleto corrigido de `Goleiro.fbx` (`GK_Parado`, `GK_Pronto`, `GK_DeslocarDir`, `GK_DeslocarEsq`, `GK_Andar`, `GK_Correr`, `GK_Recuar`, `GK_Mergulho`, `GK_Caido`, `GK_Levantar`, `GK_Salto`, `GK_Soco`, `GK_Defesa`, `GK_Carrinho`, `GK_Lancar`, `GK_Chutao`) com retarget 1:1 sem flutuação de pés, braços cruzados ou afundamento no solo; adicionados leitura contínua de desvios/cabeçadas/enfiadas, interceptação aérea de cruzamentos (encaixe ou soco), abafamento em 1x1 e arco parabólico balístico com contenção nas traves/linha de gol.
- **Câmera padrão `Estádio Ampla (EA / eFootball)` (`CameraRig`):** adicionada e definida como câmera padrão da partida (`ModosPartida[0]`), posicionada na tribuna central elevada com abertura horizontal calibrada (~84 m de visão de campo) e sutil perspectiva rumo às grandes áreas para enquadrar simultaneamente os dois lados do gramado como no EA FC / eFootball.

## [1.8.0] — 2026-11-26

- **Postura parada com pés 100% plantados no gramado:** removida a movimentação anti-natural das pernas quando parados (`Idle.fbx` levantava os pés até 35,6 cm e `GK_Pronto.fbx` até 32 cm). Gerados novos clipes nativos `Parado.fbx` (jogadores de linha e arbitragem) e `GK_Parado.fbx` (goleiros) com oscilação vertical zero nos pés e apenas respiração sutil de tronco/ombros, somados a zona morta de velocidade zero (`LocomotionAnim`, `PlayerController`, `GoalkeeperAI`) e histerese de chegada na formação (`MatchPlayer` e `RefereeAgent`).
- **Física e animações de quedas corrigidas (fim de jogadores presos/afundados no terreno):** corrigido bug crítico em `CraquezImportSettings` onde clipes com altura livre (`FreeHeightClips`) tinham `lockRootHeightY = false` sem Root Motion ativo (subtraindo ~0,88 m e enterrando corpos caídos a -0,81 m sob a grama); trocado o estado `Empurrado` em pé para `Idle_Shield_Break` (evitando ir ao chão durante um simples desequilíbrio); geradas animações nativas de futebol `Queda.fbx`, `QuedaCostas.fbx`, `CaidoDor.fbx` e `Levantar.fbx` com margem mínima garantida acima do solo, proteção anti-penetração em `FootGrounder`, seleção direcional (queda de frente vs. de costas), desvio suave ao redor de jogadores caídos e *watchdog* de recuperação automática.
- **Cobrador caminhando até a bola nas faltas e bolas paradas:** o cobrador (tanto controlado pelo jogador humano quanto pela IA) agora vai caminhando/trotando naturalmente até a bola antes de autorizar e bater faltas, escanteios, laterais e pênaltis, sem ficar travado à distância nem disparar em sprint ou teletransportar em cima da bola (`MatchSession.StartRestart`, `UpdateRestart` e `MatchPlayer.SetPieceTick`), além de impedir a troca automática de roubar o foco durante a caminhada.
- **Regras atuais do futebol de campo (IFAB 2024/2025/2026):**
  - **Acréscimos oficiais (Regra 7):** cálculo dinâmico de tempo adicional por gols, faltas, cartões, atendimento médico e substituições, anúncio de `+X MIN DE ACRÉSCIMO` aos 45'/90' e exibição `45+X'` / `90+X'` no placar.
  - **5 substituições em até 3 janelas + intervalo (Regra 3):** banco com 7 suplentes por equipe (camisas 12 a 18), opção `SUBSTITUIR ATLETA` no menu de Pausa, substituições automáticas de cansaço/tática pela IA e troca automática após atendimento médico em contusões graves, com entrada pela linha divisória.
  - **Regra dos 8 segundos do goleiro (Regra 12 — atualização IFAB 2025/2026), recuo com o pé e limite da área:** goleiro impedido de usar as mãos fora da própria grande área ou após passe deliberado com o pé de companheiro (jogando com os pés ou sofrendo tiro livre indireto; recuo de cabeça segue permitido), e punição com **escanteio** caso segure a bola com as mãos por mais de 8 segundos.
  - **DOGSO (último homem), dupla punição na área e Vantagem real de 3 s (Regra 12):** falta impedindo chance clara de gol fora da área resulta em vermelho direto; dentro da área disputando a bola aplica amarelo + pênalti; vantagem monitorada por 3 s (voltando a falta se a posse for perdida em seguida) e aplicação de cartão amarelo pendente na parada seguinte.
  - **Tiro livre indireto, regra dos dois toques, tiro de meta atual e bola ao chão (Regras 8, 9, 13–17):** cobrança indireta exige 2º toque para validar gol; cobrador proibido de tocar duas vezes seguidas na bola antes de outro atleta; tiro de meta batido com a bola imóvel no gramado permitindo saída curta dentro da própria área; bola ao chão a 4 m quando a bola atinge o árbitro em velocidade.
  - **Disputa de pênaltis (Regra 10):** opção de desempate oficial em série alternada ABAB de 5 cobranças + morte súbita quando a partida termina empatada (você bate com seus jogadores e defende com seu goleiro).
- **Malhas e texturas dos uniformes ajustadas ao corpo (`Jogador.fbx` e `Goleiro.fbx`):** modelagem refeita em `tools/blender/ajustar_uniformes.py` eliminando a barra do calção aberta em "saia/abajur", afinando a cintura cilíndrica da camisa em corte atlético em V, corrigindo o peito quadrado do goleiro, ajustando as mangas aos braços e suavizando pesos de axila e virilha; texturas e normal maps regenerados por fronteiras geométricas 3D puras em `tools/uniformes.py`, sem manchas sob os braços nem costuras serrilhadas.
- **Nova câmera `Lateral próxima (2 lados)` (`CameraRig`):** posicionada junto à linha lateral frontal em altura próxima do gramado com abertura calibrada à proporção da tela para exibir simultaneamente os dois lados e as duas traves do campo de frente.

## [1.7.0] — 2026-11-26

- **Física da bola e colisões corrigidas:** eliminada a exceção `UnityException: Tag: Ground is not defined` em `BallPhysics.OnCollisionEnter` (que abortava sons, partículas e o enfunar da rede a cada contato da bola); quique sub-passo corrigido com gravidade do passo, posição exata no plano do gramado e resgate de restituição quando o PhysX zera a velocidade vertical; sons procedurais de trave e rede e micro-vibração de câmera funcionando também no Jogo-treino 11 x 11.
- **Lógica da partida e regras revisadas:** corrigido o impedimento (Lei 11 da FIFA) para distinguir defesa/espalmada do goleiro ou desvio acidental (mantém o impedimento da origem) de domínio e passe deliberado do defensor (zera o impedimento); autoridade sobre a bola concedida ao finalizador em voleios e sobras sem dono; arremesso com as mãos do goleiro usando `PlaceAt` na mão estendida (sem nascer atrás do tronco) e varredura `OverlapCapsuleNonAlloc` escalada e sem lixo na memória; goleiros titular e adversário com rostos garantidamente distintos na partida.
- **Revisão dos corpos e esqueletos (`Jogador.fbx` e `Goleiro.fbx`):** coluna do goleiro realinhada no plano sagital (eliminado o zigue-zague ântero-posterior de ±10 cm entre `Spine`, `Spine1`, `Spine2` e `Neck`), pivôs de coxa e joelho centralizados no volume real das pernas, simetria esquerda/direita exata em todos os pares de ossos dos dois modelos com deriva zero dos vértices em repouso (`tools/blender/revisar_corpos.py`) e os 8 clipes de jogadas (`Animations/Jogador/Jogadas/*.fbx`) regenerados sobre o esqueleto revisado.
- **Cabeças, cabelos 3D e portes proporcionais:** os formatos de rosto (`FaceShapes`: testa alta, orelhas, maxilar, crânio) agora acompanham também todas as malhas de corte de cabelo (`Cabelo_*`), impedindo que o crânio atravesse o penteado; transição suave de escala no pescoço e na cabeça conforme o `Porte` e raio do `CapsuleCollider` proporcional à largura física do jogador; valores antigos do `Jogador.prefab` alinhados à física atual.
- **Movimentação e finalização aprimoradas:** arrancada de primeiro passo mais viva, inclinação procedural suave do corpo nas curvas, acelerações e freadas (`MixamoBoneSockets.SetProceduralLean`), ponto de condução dinâmico conforme a velocidade (corrigido bug em que `LateUpdate` sobrescrevia o avanço da bola a cada quadro), estabilização e impulso de aproximação na janela do chute para não "furar" bolas em movimento ou quicando baixo, checagem nos dois pés escalada pela estatura, trombadas bilaterais simétricas respeitando massa e escala real, postura defensiva de **cercar** (*jockey*) virado para a bola e fim da tremedeira dos jogadores da IA ao chegar na posição tática ou formar barreira.
- **Controles aprimorados (toque, teclado, gamepad e TV):** removido o conflito da tecla `C` entre passe e câmera (`C`/`V`/`Tab` trocam a câmera), glifos completos para PlayStation, Xbox, Nintendo Switch e TV, curva radial precisa no analógico esquerdo e espiar o campo pelo analógico direito (`InputBridge.Look`), contexto ofensivo inteligente (`HumanAttackingContext`) que impede dar carrinho ou trocar de jogador por engano durante a condução ou recepção de passe, *buffer* de chute/voleio de primeira, comando **Cercar** (`R1` / `RB` / `F` / botão `CERCAR`), troca de jogador preditiva e direcional com indicador `▽` no próximo companheiro, proteção de botões segurados na transição de posse e faixa superior (`PAUSA`/`CÂMERA`) livre de captura acidental do toque.
- **Câmeras aprimoradas:** visão em primeira pessoa (`VisaoJogador`) refeita com `ShadowCastingMode.ShadowsOnly` na cabeça e no cabelo (mantém a sombra no gramado, funciona também no Treino e elimina o "funil" que esticava o pescoço ao encolher o osso da cabeça), estabilização vertical da corrida na visão do jogador, câmera de TV com antecipação suave da velocidade da bola e zoom dinâmico ao entrar na grande área, câmera de goleiro compatível com os dois gols (`+X` e `-X`), transição suave perto da linha de fundo sem chicotear nos escanteios e contenção dentro do alambrado.
- **Instalador Windows (`Craquez3D-v1.7.0-setup.exe`):** adicionado instalador gráfico oficial em Português (NSIS, `tools/installer/build_windows_installer.py`) com ícone próprio, atalhos na Área de Trabalho e Menu Iniciar, desinstalador integrado ao Windows e prioridade automática no atualizador do jogo (`AppUpdater`).

## [1.6.0] — 2026-11-18

- **Rostos e cabelos 3D novos:** a cabeça dos jogadores e dos goleiros agora é uma malha separada (`Cabeca`) com fotos sintéticas projetadas em 3D (`Resources/Rostos/Jogador` e `Goleiro`, sem repetir dentro da partida) e 6 cortes de cabelo 3D ajustados ao crânio (`Curto`, `BlackPower`, `Moicano`, `Topete`, `Raspado`, `Cacheado`, além de `Careca`), com a cor do cabelo e o tom de pele do corpo acompanhando o rosto (`tools/blender/cabeca_cabelos.py` e `tools/rostos.py`).
- **Uniformes novos e trama de tecido:** camisa, calção, meiões e chuteiras pintados em 3D direto no corpo (`tools/uniformes.py`), contínuos entre as ilhas da UV e sem marcas antigas: Craquez FC azul com listras finas brancas, Atlético Celeste branco com faixa diagonal celeste, goleiro da casa verde, goleiro visitante laranja e arbitragem preta com detalhes amarelo-limão. Cada visual de pele tem sua própria cor de chuteira e a trama do tecido (`Fabric026`, CC0) foi somada ao normal map das regiões de pano.
- **Versão para TV (`Craquez3D-TV-v1.6.0.apk`, Google TV / Android TV 4K):** pacote próprio (`com.craquez.craquez3d.tv`, nome "Craquez 3D TV"), 32 e 64 bits (ARMv7 + ARM64, compatível com TVs Google TV / Android TV de 32 bits como TCL), banner na tela inicial da TV (Leanback), funcionamento completo por controle remoto (setas + OK + Voltar) ou joystick Bluetooth/USB sem botões de toque na tela, renderização 3D escalada (720p/1080p/1440p) mantendo menus e placar nítidos em 4K nativo, e atualização pelo próprio app buscando o APK de TV.

## [1.5.0] — 2026-11-18

- **Jogadas novas (animações próprias, para os dois lados):** finta de corpo (ameaça um lado e sai pelo outro), pedalada (a perna passa por cima da bola antes de sair), puxada com a sola, arrancada explosiva (primeiras passadas com o tronco à frente) e freada brusca vinda do sprint. Geradas com o kit de poses do projeto no esqueleto do próprio Jogador.fbx (`tools/blender/jogadoranim`).
- **Drible:** devagar continua o corte seco; em velocidade, o botão de drible faz finta de corpo ou pedalada e a bola só sai para o lado no fim da finta. Para trás, puxada com a sola; a arrancada e a freada tocam a animação própria.
- **Sprint:** a corrida de velocidade máxima usa o `Sprint_Loop` da Quaternius (passada de 7,3 m/s): no sprint a animação acelera só ~1,2x (antes 1,5x), pés sem deslizar.
- **Passes mais fortes:** o passe rasteiro chega ao companheiro a 7,5–11 m/s (antes 4,5–7,5); um passe de 20 m sai a ~13 m/s. O lançamento é mais tenso (menos tempo no ar).
- **Chutes mais fortes:** um toque rápido no chute já sai com ~40% da força (antes ~10%, chute "mascado"); força cresce mais rápido no começo e carrega em 0,7 s (antes 0,85 s). Faixas: forte 15–34 m/s, colocado 13–26, rasteiro 15–30.

## [1.4.0] — 2026-11-17

- **Corpos com proporção humana normal:** jogador e goleiro tinham tronco ~30% comprido, pernas curtas (canela principalmente) e pelve larga. Os dois modelos foram corrigidos de forma definitiva nos próprios FBX, usando como referência o esqueleto dos Universal Base Characters / Universal Animation Library da Quaternius: quadril a 52% da altura, joelho a 29%, ombros na mesma altura, pelve mais estreita. Cabeça, mãos, pés, braços, UVs, pesos e nomes dos ossos foram mantidos, então uniformes, rostos e animações continuam valendo. Script reproduzível em `tools/blender/corpo_proporcoes.py` e comparação em `tools/blender/proporcoes_antes_depois.png`.
- **Passadas maiores:** com pernas mais longas, a corrida cobre 4,5 m/s por passada (antes 3,8): menos deslizamento dos pés.
- **Condução de bola colada ao pé:** ponto de controle a 28–36 cm do jogador (antes 35–45), toques mais curtos (trote 14–30 cm, sprint 35–60 cm; antes 24–48 e 55–95), a bola se adianta no máximo 48/85 cm (antes 72/125) e o domínio "puxa" a bola com mais força.
- **Mãos do goleiro no mergulho:** o clipe de mergulho cruzava os braços em X na extensão (mãos "embaralhadas", pior no lado espelhado). Na janela do mergulho, do salto e do soco, as mãos agora vão juntas para a bola por IK, a do lado do mergulho por baixo e a outra por cima, com os cotovelos abertos.

## [1.3.0] — 2026-11-17

- **Jogo-treino:** o modo 11 x 11 passa a se chamar Jogo-treino (menu principal, tela de escolha e configurações).
- **Postura:** o ajuste dos pés no chão puxava o corpo para baixo sempre que os dois pés ficavam no ar (fase aérea da corrida): o jogador afundava até 35 cm e balançava. Agora só corrige o afundamento na hora e a flutuação sustentada, bem devagar.
- **Corpo sem deformar:** o porte (magro, forte, pesado) escalava o corpo inteiro só na largura; braços e pernas esticavam ou achatavam conforme giravam. Agora a escala é sempre uniforme, o porte alarga só o tronco e cabeça e braços mantêm a proporção.
- **Pés sem deslizar:** as animações são importadas "no lugar", então a velocidade de cada uma era 0 e o blend de locomoção usava valores fixos de chute. O setup agora mede a passada real de cada clipe (pé apoiado) e calibra o blend; a altura de cada jogador também entra na conta, e acima do clipe mais rápido a animação acelera até 1,5x.
- **Árbitros:** os assistentes corriam de frente para o lance mesmo indo para o lado (pés deslizando). Agora correm na direção do movimento e só viram para o lance quando estão parados ou devagar.
- **Física dos jogadores:** velocidades realistas (corrida ~4,7–6,1 m/s; sprint ~7,7–9,9 m/s; antes o sprint chegava a 11 m/s), aceleração que diminui perto da velocidade máxima (antes 18 m/s² constantes) e frenagem de 14 m/s². No alambrado o jogador para de verdade (antes ficava "correndo parado" contra a grade).
- **Controles de toque:** analógico flutuante, fixo ou ancorado; arrastar o analógico até a borda externa corre (anel verde); tamanho dos botões pequeno, médio ou grande (Configurações > Toque).
- **Joysticks físicos:** ao usar um controle Bluetooth/USB os botões de toque saem da tela; um toque na tela traz de volta.
- **Configurações:** linhas mais compactas e o Jogo-treino na segunda coluna, para caber as opções novas.

## [1.2.1] — 2026-11-17

- **Texturas dos uniformes:** o uniforme do goleiro visitante (laranja) e o da arbitragem (amarelo) tinham o verde/vermelho original sobrando fora das ilhas da UV (20% e 5% da textura), que vazava como filetes nas costuras pelos mipmaps; a gola do goleiro visitante também ficava verde. `tools/make_kits.py` agora recolore até o pescoço e preenche o espaço entre as ilhas com a cor vizinha; as duas texturas foram regeneradas.
- **Cabelo do goleiro:** o uniforme era aplicado depois do penteado 3D, então black power, coque e faixa do goleiro ganhavam a textura do uniforme. A ordem foi corrigida e o penteado nunca recebe o material do uniforme.
- **Partículas:** o gerenciador de efeitos nunca era criado (poeira de chute e de passada, carrinho e mergulho do goleiro nunca apareciam). Ele foi refeito: materiais URP próprios (sem partículas rosa), uma textura do Kenney por efeito (o modo Sprites exigia todas na mesma textura), pool reaproveitado em vez de criar/destruir a cada passo, sem o rastro da bola que ficaria tocando no centro do campo, poeira que some com o gramado molhado, tufo de grama no chute forte e estrelas no gol.
- **Qualidade baixa:** texturas em meia resolução e menos poeira, para celulares com pouca memória.
- **Atualizador:** se a Release ainda não tem o APK (só o build Windows saiu), o Android não oferece a atualização. Antes baixava a página da Release como se fosse o APK.
- **Memória:** ao sair da partida, efeitos são limpos e as texturas de pele/cabelo dos jogadores são liberadas.
- **Diagnóstico (CI):** a partida automática grava o log pelo stdout (o arquivo de log não era criado e o passo só estourava o tempo) e tira fotos da partida para conferir as texturas.

## [1.2.0] — 2026-11-17

- **Partida 11 x 11 (modo novo):** Craquez FC x Atlético Celeste, com escolha do seu time, clima, duração (2 x 2 a 2 x 12 min), dificuldade e câmera. Tem dois tempos com troca de lado no intervalo, placar, relógio, estatísticas no fim e a opção de jogar de novo.
- **Corpos novos:** jogador e goleiro trocados pelos modelos novos, com esqueleto Mixamo próprio (pesos automáticos, braços em T). As animações antigas usam o esqueleto original como referência e chegam aos corpos novos pelo retarget Humanoid da Unity. **Bola nova** com a arte "Craquez".
- **Uniformes iguais por time:** todos da casa vestem o uniforme azul e todos os visitantes o branco, transferidos dos modelos de uniforme para o corpo do jogador (peito, número e escudos completos). Goleiro da casa verde, goleiro visitante laranja, arbitragem preta e amarela.
- **Elencos:** 22 jogadores e 2 goleiros, com nome e número.
- **Cada jogador é diferente:** 8 aparências, combinando pele (clara, morena, negra), cabelo (preto, castanho, loiro, ruivo) e barba (cheia, sem barba, cavanhaque, bigode, por fazer); **formato do rosto 3D** próprio (maxilar largo ou fino, queixo longo ou curto, nariz grande, bochechas, testa alta, orelhas de abano, rosto comprido), gerado pelo jogo sobre a malha da cabeça; penteado (natural, black power, moicano, coque ou faixa), altura de 1,66 m a 1,97 m conforme a posição e porte (magro, normal, forte, pesado) com peso em kg. O corpo influencia trombadas, velocidade, aceleração e cabeceio. Altura, peso e porte aparecem no cartão do jogador.
- **Inteligência:** cada jogador tem atributos e mentalidade próprios (ofensividade, criatividade, disciplina, agressividade, espírito de equipe, frieza, liderança). Com a bola, ele escolhe entre finalizar, passar, lançar, cruzar, conduzir, driblar e afastar. Sem a bola, dá opção de passe, infiltra sem ficar impedido, pressiona, fecha linhas de passe, marca e recompõe. Na comemoração, os mais solidários correm para abraçar o autor do gol.
- **Regras:** saída de bola, lateral, escanteio, tiro de meta, falta (com barreira), pênalti, impedimento, vantagem, cartões amarelo e vermelho (expulsão) e atendimento médico.
- **Arbitragem:** árbitro no sistema diagonal e dois assistentes em laterais opostas, cada um alinhado ao penúltimo defensor da sua metade, com bandeira, cartões e apito.
- **Física dos jogadores:** trombadas com troca de quantidade de movimento conforme massa e velocidade, desequilíbrio, quedas, contusões (o jogador fica mais lento), carrinho, bote, divididas, domínio que pode escapar com a bola rápida e escorregões no gramado molhado.
- **Animações gratuitas:** Universal Animation Library 1 e 2 da Quaternius (licença CC0): quedas, levantar, atingido, empurrado, carrinho, arremesso lateral, comemorações, reclamação e locomoção e gestos dos árbitros.
- **HUD:** nomes fixos sobre os jogadores, cartão do jogador controlado (função, perfil e fôlego) e minimapa no centro, embaixo. Nomes e minimapa podem ser desligados em Configurações ou na Pausa.
- **Câmera:** nova **visão do jogador** (primeira pessoa, sem ver a própria cabeça), além de TV, atrás do jogador, aérea e dinâmica.
- **Chuva e tempestade:** a chuva vem em ondas de intensidade, o gramado encharca com o tempo, há névoa de respingos rente ao chão, rastro d'água da bola, gotas na lente da câmera, raios visíveis no céu e torcida e apito sintetizados.
- **Controles da partida:** com a bola, ✕ = passe, △ = lançamento, ○/□ = chute. Sem a bola, ✕ = desarme, ○ = carrinho e L1 = trocar de jogador. Os botões de toque mudam de nome conforme a situação.
- **Comandos na tela:** um painel mostra os comandos do momento ("COM A BOLA" / "SEM A BOLA") e pisca ao ganhar ou perder a posse; mostra os botões do controle, as teclas ou os botões de toque, conforme o aparelho.
- **Toque mais responsivo:** o toque é lido antes da partida em cada quadro (sem atraso de um quadro), toques muito rápidos contam, a área dos botões é maior, o analógico responde mais cedo, e o passe apertado um pouco antes de a bola chegar é feito assim que você domina.
- **Câmera TV mais próxima** do lance, com o mesmo ângulo. **Minimapa mais transparente.**
- **Erros na tela:** a caixa vermelha que cobria o jogo virou um selo pequeno e translúcido no canto (toque para ver os detalhes), sem repetir o mesmo erro.
- O esqueleto antigo e não utilizado do modo 11 x 11 (`TeamAI`, `CollectiveMatchMode`, `FootballRulesEngine`, `RefereeSystem`, `PlayerAttributes`) foi substituído por esta implementação.
- **Branch `feat/partida-11x11` mesclada na `main`:** o 11 x 11 da 1.1.4 (não publicada; `MatchSession11v11`, passes do `TeamAI`) foi substituído por esta implementação. Ficam da main o build Windows (`CraquezCI.BuildWindows`), os nomes alternativos de ossos do `MixamoBoneSockets` e as verificações nulas do `TrainingSession`.
- **Correção:** `MixamoBoneSockets` não usa mais `RightArm`/`LeftArm` (braço) como antebraço quando o antebraço não é achado pelo nome; agora cai no Avatar Humanoid.
- **CI Windows:** o workflow "Windows: build e Release" rodava scripts bash no PowerShell do `windows-latest` (falhava no primeiro passo) e o game-ci no Windows exige licença Pro. Agora roda em Linux (imagem `windows-mono`), gera o `.zip` e o anexa à mesma Release do APK.
- **CI:** Android e Windows publicam na mesma Release sem conflito (quem chegar primeiro cria, o outro só anexa o arquivo).

## [1.1.3] — 2026-11-16

- **Correções de Malha e Ossos:** `MixamoBoneSockets` agora suporta nomes de ossos `LeftToes`/`RightToes` (usados pelo modelo `Jogador.fbx`), eliminando jogadores desfigurados/IK quebrado.
- **Controle de Bola:** `ballControlDistance` corrigido de `0.24` para `0.40` (faixa válida 0.30–0.50) nos prefabs `Jogador` e `Goleiro`.
- **Input System:** Habilitado *Active Input Handling = Both* (`activeInputHandler: 2`) para ativar o Input System 1.20.1 já instalado, melhorando suporte a gamepads.
- **Unity:** Confirmada versão 6000.6.9f1 (Unity 6), compatível com todos os pacotes.

## [1.1.2] — 2026-11-16

- **Modo 11v11:** Inclui o modo coletivo (`CollectiveMatchMode`, `TeamAI`, `FootballRulesEngine`, `RefereeSystem`, `PlayerAttributes`) e os sistemas de áudio e partículas (`AudioManager`, `ParticleEffectsManager`), que ainda não tinham sido incluídos em um APK.
- **CI:** Removido o workflow "Unity Build" (`unity-build.yml`), que tentava gerar builds de Windows e Linux e falhava (Unity 6000.0.86f1 em vez de 6000.6.9f1, sem ativação de licença). O jogo é Android: o APK e a Release saem só do workflow "Android: build e Release".
- **Versão:** As tags `v1.1.0` e `v1.1.1` já existiam sem APK, por isso esta versão é a 1.1.2.

## [0.5.9] — 2026-11-15

- **Goleiro (Locomoção 2D e Novas Animações):** Adicionadas animações `GK_Andar` e `GK_Correr` (de `Craquez-GK.zip`), `GK_Recuar`, `GK_Espera` e `GK_Soco`, com BlendTree 2D (`Lateral` + `Forward`) para avançar/recuar/deslocar naturalmente, e duração sincronizada de mergulho e levantamento.
- **Atacante (Física de Chutes Aéreos e Domínio):** Liberado contato em bolas altas (`y <= 2.35m`) para `Cabeceio` e `Voleio`, e acionamento de `Dominio` ao parar a bola.

## [0.5.8] — 2026-11-15

- **Goleiro:** Restaurado mergulho lateral real em `GK_Mergulho` (esquerda/direita via `Mirror`) e incluídas todas as animações extras (`GK_Orientar`, `GK_PosicionarBola`, `GK_Frustracao`, `GK_Carrinho`).
- **Atacante:** Incluídas todas as animações disponíveis de futebol (`Dominio`, `Cabeceio`, `Voleio`, `Carrinho`) integradas ao `AnimatorController` e ao `PlayerController`.

## [0.5.7] — 2026-11-15

- **Goleiro:** Corrigida a colisão contínua em `FixedUpdate` para defender/bloquear qualquer bola na direção do corpo ou luvas mesmo antes do mergulho completo; reação reajustada e faixa central reduzida (`< 0.42m`) para acionar mergulhos laterais (`GK_Mergulho`) e saltos (`GK_Salto`) além da defesa central.
- **Atacante:** Velocidade de corrida aumentada (`jogSpeed = 6.8 m/s`, `sprintSpeed = 10.4 m/s`, `acceleration = 24 m/s²`) com escala de animação sincronizada no `AnimatorController`.

## [0.5.6] — 2026-11-15

- **Atacante:** Substituído pelo modelo `Atacante.glb` (sem `Icosphere`, texturas Albedo/Normal/MetallicSmoothness atualizadas) com todos os movimentos (`Andar` e `Correr` nativos + `Idle`, `Trote`, `Disparada`, `ChuteForte`, `ChuteColocado`, `Cavadinha`, `ChuteRasteiro` e `Drible` retargeted).
- **Goleiro:** Removida elevação artificial `p.y` que fazia o goleiro flutuar no mergulho/salto, removido IK forçado nas mãos durante defesas e recuperações, ampliado ganho de locomoção lateral/frontal e substituído `GK_Defesa` por mocap real Mixamo.

## [0.5.5] — 2026-11-15

- **Goleiro:** Animações de defesa (`GK_Mergulho`, `GK_Caido`, `GK_Levantar`, `GK_Salto`) substituídas por mocap real Mixamo, reação sincronizada ao tempo de voo da bola e movimentação lateral suavizada.
- **Atacante:** Corpo alinhado sem distorção de `Hips` ou `LookAt` IK durante o chute; contato do chute validado apenas com o pé à frente e ponto de preparo estável à frente do corpo.

## [0.5.4] — 2026-11-15

- **Goleiro:** Removido o IK estático dos braços durante o posicionamento normal, liberando as animações nativas (`GK_Pronto`, `GK_DeslocarEsq`, `GK_DeslocarDir`).
- **Sem Vulto:** Desativado `RigidbodyInterpolation.Interpolate` nos corpos cinemáticos do atacante e goleiro.
- **Chutes e Condução:** Janelas de impacto sincronizadas ao movimento real do pé (`speed = 1.25x`) e condução magnética mais próxima ao pé (`0.24m–0.34m`).

## [0.5.3] — 2026-11-15

- **HUD e Menus:** Removidos os avisos centrais de gol/fora/nova bola e o botão "Nova Bola"; texto "Toque na tela para iniciar" agora aparece limpo (sem moldura) no quadro final do logo.
- **Goleiro:** Reposição automática com as mãos (`GK_Lancar`) ou chutão (`GK_Chutao`) após defesas e gols.
- **Atacante e Rosto:** Novos chutes (`ChuteForte`, `ChuteColocado`, `Cavadinha`, `ChuteRasteiro`) e drible (`Drible`) no rig `SmartRigArmature`, corrigindo distorções faciais e pés flutuantes.
- **Poças e Chuva:** Passadas geram ondas e respingos nas poças (com leve arrasto), e uniformes/pele refletem a chuva.

## [0.5.2] — 2026-11-15

- **Jogador (`Idle`):** Removido o movimento de mexer as pernas olhando para baixo; postura parada limpa e natural.
- **Goleiro:** Implementado o pacote de animações reais (base pronta, passadas laterais, salto alto e mergulho) com pés firmes no chão.
- **Poças d'água:** Novo visual orgânico com bordas suaves (`Poca_Mascara`), reflexo calibrado e anéis concêntricos.
- **Atualizações:** Notas de versão sintetizadas e diretas.

## [0.5.1] — 2026-11-14

- **Modelos 3D:** Goleiro e jogador substituídos pelas malhas originais de alta definição do Meshy.
- **Texturas 4K:** Mapas PBR em PNG sem perdas (Albedo, Normal e Metallic/Smoothness).
- **Esqueleto:** Alinhamento em T-pose canônica preservando normais originais.

## [0.5.0] — 2026-11-14

- **Colisão em 3 Camadas:** Cápsula principal isolada da bola (fim dos rebotes invisíveis).
- **Locomoção e Chutes:** Curva de aceleração/frenagem suave, condução magnética e chutes precisos.
- **Sistema de Goleiro:** Posicionamento no arco do gol, defesa por quadrantes e encaixe nas luvas.

## [0.4.0] — 2026-11-14

- **Animações:** Transferência das animações nativas sem torção nos pés.
- **Defesas:** Detecção contínua nas mãos do goleiro contra chutes fortes.

## [0.3.1] — 2026-11-14

- **Aterramento (`FootGrounder`):** Ajuste automático da altura dos pés sobre o gramado.

## [0.3.0] — 2026-11-14

- **Esqueleto e Câmera:** Correção da pose base dos modelos, câmera mais próxima e botão Sair.

## [0.2.0] — 2026-11-14

- **Interface e Comandos:** Novo visual dos menus/HUD, condução por toques, chute rasteiro e dribles.

## [0.1.4] — 2026-11-14

- **Android:** Correção do colisor das traves no build IL2CPP e novo ícone adaptativo.

## [0.1.3] — 2026-11-14

- **Vídeo e Sombras:** Abertura convertida para WebM e sombras suaves no Unity 6 (URP).

## [0.1.2] — 2026-11-14

- **CI/CD:** Geração e publicação automática do APK assinado via GitHub Actions.

## [0.1.1] — 2026-11-14

- **Pesos de Malha:** Correção dos pesos de pele na cabeça do goleiro e mãos do jogador.

## [0.1.0] — 2026-11-14

- **Lançamento Inicial:** Arena de Treino com física da bola, climas dinâmicos (Sol, Chuva, Tempestade), modos Atacante/Goleiro e atualização integrada.
