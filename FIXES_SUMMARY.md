# Resumo das Correções - Craquez 3D

## Problemas Identificados

### 1. Animações do Goleiro
- **Problema**: Goleiros "deslizam" no campo sem animação de pernas adequada
- **Causa**: O Animator Controller usava apenas um BlendTree genérico "Locomocao" com 5 motions, ignorando as 20+ animações específicas do goleiro (GK_Pronto, GK_Andar, GK_Correr, GK_DeslocarDir/Esq, GK_Recuar, GK_Orientar, GK_Espera, etc.)
- **Problema**: Braços não se moviam durante locomoção (apenas durante mergulhos/defesas)
- **Causa**: IK dos braços só ativava em `DiveHandsIK()` durante estado `Defendendo`

### 2. Física do Goleiro
- **Problema**: Cápsula collider horizontal durante mergulho não acompanhava o quadril (Hips)
- **Causa**: Centro da cápsula fixo, não atualizado durante a animação de mergulho

## Correções Implementadas

### 1. Novo Componente: `GoalkeeperLocomotion.cs`
**Arquivo**: `Assets/Craquez/Scripts/Runtime/GoalkeeperLocomotion.cs`

**Funcionalidades**:
- Sistema de estados de animação baseado na velocidade e direção real do goleiro
- Transições suaves entre 7 estados:
  - `Idle` (GK_Pronto / GK_Espera) - parado
  - `WalkForward` (GK_Andar) - caminhada para frente
  - `RunForward` (GK_Correr) - corrida
  - `WalkBack` (GK_Recuar) - movimento para trás
  - `SidestepRight` (GK_DeslocarDir) - deslocamento lateral direita
  - `SidestepLeft` (GK_DeslocarEsq) - deslocamento lateral esquerda
  - `Orient` (GK_Orientar) - orientação/ajuste de posição

- **Animação Procedural dos Braços**:
  - Balanço natural contra-lateral (braço oposto à perna que avança)
  - Frequência e amplitude proporcionais à velocidade
  - IK hints nos cotovelos para evitar cruzamento dos antebraços
  - Ativo durante `Estado.Posicionando` e `Estado.Recuperando`

- Compatibilidade com BlendTree genérico (parâmetros Lateral, Forward, Speed, Mirror)
- Suporte opcional a parâmetro `GKState` (Int) para máquina de estados no Controller

### 2. Atualizações em `GoalkeeperAI.cs`

**Mudanças**:
- Adicionado referência ao `GoalkeeperLocomotion` no `Awake()`
- `Update()` agora delega controle de parâmetros de locomoção para `GoalkeeperLocomotion` quando:
  - Estado = `Posicionando` ou `Recuperando`
  - Não está mergulhando (`!diving`)
  - Não é controle humano (`!humanControlled`)

- `ResetTo()` agora inicia no estado `GK_Pronto` em vez de `Locomocao`

- Novo método `UpdateDiveCapsule()`:
  - Atualiza centro da cápsula horizontal durante mergulho para seguir posição do quadril (Hips)
  - Evita que o collider flutue ou afunde durante a animação de mergulho

- Chamada a `UpdateDiveCapsule()` em `UpdateDefending()` durante `diving`

### 3. Script de Debug: `GoalkeeperDebug.cs`
**Arquivo**: `Assets/Craquez/Scripts/Runtime/GoalkeeperDebug.cs`

**Funcionalidades**:
- Interface visual no Editor para testar animações
- Toolbar para selecionar estado de animação
- Sliders para velocidade, velocidade lateral, velocidade frontal
- Botão para forçar estado de animação
- Botão para resetar goleiro
- Gizmos para visualizar velocidade, cápsula collider, targets de IK

## Como Testar

1. **No Unity Editor**:
   - Abra a cena do jogo
   - Selecione o GameObject do goleiro
   - Adicione o componente `GoalkeeperDebug` (ou verifique se já existe via `GoalkeeperAI.Awake()`)
   - Em Play Mode, use a janela de debug no canto superior esquerdo para testar animações

2. **Verificações Esperadas**:
   - Goleiro parado: animação `GK_Pronto` ou `GK_Espera` (alterna a cada 5s)
   - Goleiro andando para frente: `GK_Andar` (velocidade < 3.5) ou `GK_Correr` (velocidade > 3.5)
   - Goleiro movendo lateralmente: `GK_DeslocarDir` ou `GK_DeslocarEsq` (com Mirror automático)
   - Goleiro recuando: `GK_Recuar`
   - Braços balançam naturalmente durante movimento
   - Durante mergulho: animações `GK_Mergulho`, `GK_Carrinho`, `GK_Salto`, `GK_Soco` controladas pelo `GoalkeeperAI` original

3. **Física do Mergulho**:
   - Cápsula collider horizontal acompanha o quadril durante o mergulho
   - Transição suave para cápsula vertical ao levantar (`GK_Levantar`)

## Arquivos Modificados

1. `Assets/Craquez/Scripts/Runtime/GoalkeeperAI.cs` - Integração com novo sistema de locomoção
2. `Assets/Craquez/Scripts/Runtime/GoalkeeperLocomotion.cs` - **NOVO** - Sistema de locomoção do goleiro
3. `Assets/Craquez/Scripts/Runtime/GoalkeeperDebug.cs` - **NOVO** - Ferramenta de debug

## Notas Técnicas

### Parâmetros do Animator Necessários
O `GoalkeeperLocomotion` usa os seguintes parâmetros (já existentes no Controller):
- `Lateral` (Float) - velocidade lateral normalizada
- `Forward` (Float) - velocidade frontal normalizada
- `Speed` (Float) - velocidade total
- `Mirror` (Bool) - espelhamento para animações laterais
- `GKState` (Int, **opcional**) - estado atual da máquina de estados (0-6)

### Estados de Animação Referenciados
O script verifica existência via `anim.HasState()` antes de dar CrossFade:
- `GK_Pronto` (idle principal)
- `GK_Espera` (idle alternativo)
- `GK_Andar` (caminhada)
- `GK_Correr` (corrida)
- `GK_Recuar` (passos para trás)
- `GK_DeslocarDir` (sidestep direita)
- `GK_DeslocarEsq` (sidestep esquerda)
- `GK_Orientar` (ajuste de orientação)

**Fallback**: Se estado não existir, usa `Locomocao` (BlendTree genérico)

### Compatibilidade
- Mantém toda a lógica original de `GoalkeeperAI` para:
  - Posicionamento em arco (GK_Alert)
  - Predição de trajetória e seleção de quadrante
  - Física de mergulho (Dive Impulse + Motion Warping)
  - Resolução de defesa (Catch vs Parry)
  - Reposição de bola (arremesso, chutão, tiro de meta)
  - Controle humano (modo goleiro)

## Próximos Passos Recomendados

1. **Adicionar parâmetro `GKState` no Animator Controller** (Goleiro.controller):
   - Abra o Controller
   - Adicione parâmetro Int chamado `GKState`
   - Configure transições baseadas neste parâmetro se desejar máquina de estados visual

2. **Verificar animações no Mixamo**:
   - Confirmar que `GK_DeslocarDir` e `GK_DeslocarEsq` são loops suaves
   - Ajustar `GK_Recuar` para movimento natural para trás

3. **Ajustar thresholds de velocidade** em `DetermineAnimState()` se necessário:
   - `speed < 0.3f` = idle
   - `speed > 3.5f` = run vs walk
   - `absLat > absFwd * 1.5f` = sidestep

4. **Testar em diferentes cenários**:
   - Treino de finalização
   - Partida 11x11
   - Controle humano do goleiro
   - Diferentes velocidades de chute