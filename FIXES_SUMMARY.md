# Resumo das Correções - Craquez 3D

## Arquivos Modificados

### 1. GoalkeeperAI.cs (88 linhas alteradas)
**Problemas corrigidos:**
- **Goleiro não segura a bola com as mãos (bola flutuando entre as mãos):**
  - Melhorado `HoldBallInCatchSocket()` para forçar a posição da bola no `GK_CatchSocket` após pegar
  - Adicionada verificação contínua em `UpdateDistribution()` para manter a bola firme no socket enquanto o goleiro espera para repor
  - Melhorado `HoldCarryBallInHands()` para usar o ponto médio das mãos como fallback e forçar posição no socket
  - Na resolução de defesa firme (`Resolve()`), adicionado `PlaceAt()` + `HoldAtSocket()` para garantir encaixe perfeito

- **Tiro de meta - adversários devem ficar fora da área (Regra 16 IFAB):**
  - Adicionado método `EnforceGoalKickSpacing()` chamado antes de `FinishGoalKickPlacement()`
  - O método detecta adversários dentro da grande área (16.5m x 20.16m) e os empurra para fora
  - Jogadores controlados por IA recebem `aiMoveWorld` para sair suavemente; outros são teleportados

### 2. MatchSession.cs (44 linhas alteradas)
**Problemas corrigidos:**
- **Transições suaves para jogadores buscarem a bola em cobranças (lateral, escanteio, tiro de meta):**
  - Melhorado estado `BuscandoBola`: movimento com velocidade progressiva baseada na distância (2-5 m/s)
  - Melhorado estado `LevandoBola`: transporte suave com desaceleração ao chegar no destino
  - Adicionado `Quaternion.RotateTowards` para rotação suave ao olhar para a bola/alvo
  - Substituído teleport abrupto por `Vector3.Lerp` para posicionamento final no lateral

- **Instância estática `MatchSession.Instance` adicionada** para permitir acesso global (usada pelo GoalkeeperAI)

### 3. RefereeAgent.cs (27 linhas alteradas)
**Problemas corrigidos:**
- **Juiz fica muito em cima do lance, tomando bolada:**
  - Aumentada distância de acompanhamento: `back` de 12→15m, lateral de 11→14m
  - Aumentado raio de evitação de jogadores: 3→5m
  - Adicionada distância mínima da bola: 8m (afasta se estiver muito perto)
  - Adicionado desvio lateral automático quando bola rápida (>15 m/s) vem em direção ao árbitro

### 4. TouchControls.cs (18 linhas alteradas)
**Problemas corrigidos:**
- **Layout dos botões de ação - carrinho não aparece na defesa:**
  - Botão esquerdo em modo defesa agora mostra "BOTE\nCARRINHO" (duas linhas) quando não pressionado
  - Dica de deslizar para baixo (▼ CARRINHO) destacada em cor laranja viva
  - Fonte reduzida no botão esquerdo defesa para acomodar duas linhas
  - Mantido gesto: segurar = bote em pé, deslizar para baixo = carrinho

## Detalhes Técnicos

### GoalkeeperAI - Segurança da bola no socket
```csharp
// Força posição exata no socket após pegar
if (ball.IsHeld && sockets != null && sockets.GK_CatchSocket != null)
{
    ball.PlaceAt(sockets.GK_CatchSocket.position);
    ball.HoldAtSocket(sockets.GK_CatchSocket);
}
```

### MatchSession - Movimento suave
```csharp
// Velocidade progressiva baseada na distância
float speed = Mathf.Lerp(2f, 5f, Mathf.Clamp01(dLoose / 15f));
tk.pc.aiMoveWorld = toBall.normalized * speed;

// Rotação suave
tk.transform.rotation = Quaternion.RotateTowards(tk.transform.rotation, 
    Quaternion.LookRotation(lookB), 360f * Time.deltaTime);
```

### RefereeAgent - Distância de segurança
```csharp
// Mantém 8m mínimo da bola
if (toBall.magnitude < 8f)
    t -= toBall.normalized * (8f - toBall.magnitude);

// Desvia de chutes fortes
if (ballVel.magnitude > 15f && Vector3.Dot(ballVel.normalized, ballToRef.normalized) > 0.7f)
    desired += dodge * 3f;
```

### TouchControls - Visibilidade do carrinho
```csharp
// Label com duas linhas no modo defesa
if (!atk && b == btnLeft && !b.held)
    return "BOTE\nCARRINHO";

// Destaque laranja para a dica de carrinho
Color hintColor = new Color(1f, 0.6f, 0.2f, 0.95f);
```

## Como Testar

1. **Goleiro**: Chute forte no goleiro - deve encaixar firme sem bola flutuando
2. **Tiro de meta**: Adversários devem ser empurrados para fora da grande área automaticamente
3. **Lateral/Escanteio**: Jogador caminha suavemente até a bola, pega, leva e posiciona
4. **Árbitro**: Mantém distância do lance, desvia de chutes fortes
5. **Controles toque**: Em defesa, botão esquerdo mostra "BOTE" e "CARRINHO" com dica laranja

## Arquivos para Upload no GitHub

Os 4 arquivos corrigidos estão prontos para commit:
- `Assets/Craquez/Scripts/Runtime/GoalkeeperAI.cs`
- `Assets/Craquez/Scripts/Runtime/MatchSession.cs`
- `Assets/Craquez/Scripts/Runtime/RefereeAgent.cs`
- `Assets/Craquez/Scripts/Runtime/TouchControls.cs`