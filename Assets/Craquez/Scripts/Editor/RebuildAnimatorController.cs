using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Craquez.Editor
{
    /// <summary>
    /// Rebuilds the Jogador Animator Controller with all required states and transitions.
    /// Run from: Tools > Craquez > Rebuild Animator Controller
    /// </summary>
    public static class RebuildAnimatorController
    {
        private const string ControllerPath = "Assets/Craquez/Gerado/Animacao/Jogador.controller";
        private const string AnimationsRoot = "Assets/Craquez/Animations/Jogador";

        [MenuItem("Tools/Craquez/Rebuild Animator Controller")]
        public static void Rebuild()
        {
            // Delete existing controller to force recreation
            if (File.Exists(ControllerPath))
            {
                AssetDatabase.DeleteAsset(ControllerPath);
                AssetDatabase.Refresh();
            }

            var controller = UnityEditor.Animations.AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);

            // Add parameters
            AddParameters(controller);

            // Get the default layer (created by CreateAnimatorControllerAtPath)
            var layer = controller.layers[0];
            layer.name = "Base Layer";
            layer.defaultWeight = 1f;
            layer.iKPass = true;

            var sm = layer.stateMachine;
            sm.entryPosition = new Vector3(100, 100, 0);
            sm.exitPosition = new Vector3(800, 100, 0);
            sm.anyStatePosition = new Vector3(100, 20, 0);
            sm.defaultState = null;

            // Update the layer in the controller
            controller.layers = new[] { layer };

            // Dictionary to hold created states
            var states = new Dictionary<string, AnimatorState>();
            var clipMap = new Dictionary<string, AnimationClip>();

            // Load all animation clips from FBX files
            LoadAnimationClips(clipMap);

            // Define all states with their animation clips
            var stateDefs = new List<StateDef>
            {
                // Locomotion blend tree
                new StateDef("Locomocao", null, true, new Vector3(200, 0, 0)),

                // Idle/Parado
                new StateDef("Parado", GetClip(clipMap, "Parado"), false, new Vector3(200, 80, 0)),

                // Movement
                new StateDef("Andar", GetClip(clipMap, "Andar"), false, new Vector3(240, -80, 0)),
                new StateDef("Trote", GetClip(clipMap, "Trote"), false, new Vector3(240, -150, 0)),
                new StateDef("Correr", GetClip(clipMap, "Correr"), false, new Vector3(240, -220, 0)),
                new StateDef("Disparada", GetClip(clipMap, "Disparada"), false, new Vector3(240, -290, 0)),
                new StateDef("Freada", GetClip(clipMap, "Freada"), false, new Vector3(240, -360, 0)),

                // Ball control
                new StateDef("Dominio", GetClip(clipMap, "Dominio"), false, new Vector3(350, 200, 0), 1.25f),
                new StateDef("DominioCurto", GetClip(clipMap, "DominioCurto"), false, new Vector3(350, 270, 0), 1.25f),
                new StateDef("PegarBola", GetClip(clipMap, "PegarBola"), false, new Vector3(350, 340, 0)),
                new StateDef("ColocarBola", GetClip(clipMap, "ColocarBola"), false, new Vector3(350, 410, 0)),

                // Shooting
                new StateDef("ChuteForte", GetClip(clipMap, "ChuteForte"), false, new Vector3(500, -200, 0), 1.25f),
                new StateDef("ChuteColocado", GetClip(clipMap, "ChuteColocado"), false, new Vector3(500, -130, 0), 1.25f),
                new StateDef("ChuteRasteiro", GetClip(clipMap, "ChuteRasteiro"), false, new Vector3(500, -60, 0), 1.25f),
                new StateDef("Cavadinha", GetClip(clipMap, "Cavadinha"), false, new Vector3(500, 10, 0), 1.25f),
                new StateDef("Voleio", GetClip(clipMap, "Voleio"), false, new Vector3(500, 80, 0), 1.25f),

                // Header
                new StateDef("Cabeceio", GetClip(clipMap, "Cabeceio"), false, new Vector3(500, 200, 0), 1.25f),

                // Skills
                new StateDef("Drible", GetClip(clipMap, "Drible"), false, new Vector3(650, 200, 0), 1.15f),
                new StateDef("Arrancada", GetClip(clipMap, "Arrancada"), false, new Vector3(650, 270, 0)),
                new StateDef("PuxadaDir", GetClip(clipMap, "PuxadaDir"), false, new Vector3(650, 340, 0)),
                new StateDef("PuxadaEsq", GetClip(clipMap, "PuxadaEsq"), false, new Vector3(650, 410, 0)),
                new StateDef("PedaladaDir", GetClip(clipMap, "PedaladaDir"), false, new Vector3(650, 480, 0)),
                new StateDef("PedaladaEsq", GetClip(clipMap, "PedaladaEsq"), false, new Vector3(650, 550, 0)),
                new StateDef("FintaCorpoDir", GetClip(clipMap, "FintaCorpoDir"), false, new Vector3(650, 620, 0)),
                new StateDef("FintaCorpoEsq", GetClip(clipMap, "FintaCorpoEsq"), false, new Vector3(650, 690, 0)),

                // Slide tackle
                new StateDef("CarrinhoInicio", GetClip(clipMap, "Carrinho"), false, new Vector3(800, -200, 0)),
                new StateDef("Carrinho", GetClip(clipMap, "Carrinho"), false, new Vector3(800, -130, 0)),
                new StateDef("CarrinhoFim", GetClip(clipMap, "Carrinho"), false, new Vector3(800, -60, 0)),

                // Falls
                new StateDef("Queda", GetClip(clipMap, "Queda"), false, new Vector3(800, 200, 0)),
                new StateDef("QuedaCostas", GetClip(clipMap, "QuedaCostas"), false, new Vector3(800, 270, 0)),
                new StateDef("Levantar", GetClip(clipMap, "Levantar"), false, new Vector3(800, 340, 0)),
                new StateDef("CaidoDor", GetClip(clipMap, "CaidoDor"), false, new Vector3(800, 410, 0)),

                // Stagger
                new StateDef("Atingido", GetClip(clipMap, "Dominio"), false, new Vector3(950, -200, 0)),
                new StateDef("AtingidoCabeca", GetClip(clipMap, "Dominio"), false, new Vector3(950, -130, 0)),
                new StateDef("Empurrado", GetClip(clipMap, "Dominio"), false, new Vector3(950, -60, 0)),

                // Passing
                new StateDef("PasseCurto", GetClip(clipMap, "PasseCurto"), false, new Vector3(500, 300, 0)),
                new StateDef("PasseLongo", GetClip(clipMap, "PasseLongo"), false, new Vector3(500, 370, 0)),

                // Set pieces
                new StateDef("Lateral", GetClip(clipMap, "Lateral"), false, new Vector3(350, 480, 0)),

                // Celebrations (need to create if missing)
                new StateDef("Comemorar", null, false, new Vector3(1100, 200, 0)),
                new StateDef("ComemorarSim", null, false, new Vector3(1100, 270, 0)),
                new StateDef("Reclamar", null, false, new Vector3(1100, 340, 0)),
            };

            // Create states
            foreach (var def in stateDefs)
            {
                var state = sm.AddState(def.name, def.position);
                if (def.isBlendTree)
                {
                    state.motion = CreateLocomotionBlendTree(clipMap);
                }
                else if (def.clip != null)
                {
                    state.motion = def.clip;
                    state.speed = def.speed;
                }
                else
                {
                    if (clipMap.TryGetValue(def.name, out var clip))
                    {
                        state.motion = clip;
                        state.speed = def.speed;
                    }
                    else
                    {
                        Debug.LogWarning($"[RebuildAnimator] Missing clip for state: {def.name}");
                    }
                }
                state.writeDefaultValues = true;
                state.iKOnFeet = false;
                states[def.name] = state;
            }

            // Set default state
            if (states.TryGetValue("Locomocao", out var locoState))
            {
                sm.defaultState = locoState;
            }

            // Create transitions
            CreateTransitions(sm, states);

            // Save
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[RebuildAnimator] Controller rebuilt successfully with {states.Count} states!");
        }

        private static void AddParameters(AnimatorController controller)
        {
            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            controller.AddParameter("Direction", AnimatorControllerParameterType.Float);
            controller.AddParameter("Angle", AnimatorControllerParameterType.Float);
            controller.AddParameter("Mirror", AnimatorControllerParameterType.Bool);
            controller.AddParameter("GKState", AnimatorControllerParameterType.Int);
        }

        private static void LoadAnimationClips(Dictionary<string, AnimationClip> clipMap)
        {
            var guids = AssetDatabase.FindAssets("t:AnimationClip", new[] { AnimationsRoot });
            foreach (var guid in guids)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var clips = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>();
                foreach (var clip in clips)
                {
                    if (!clipMap.ContainsKey(clip.name))
                    {
                        clipMap[clip.name] = clip;
                    }
                }
            }
            Debug.Log($"[RebuildAnimator] Loaded {clipMap.Count} animation clips");
        }

        private static AnimationClip GetClip(Dictionary<string, AnimationClip> map, string name)
        {
            return map.TryGetValue(name, out var clip) ? clip : null;
        }

        private static BlendTree CreateLocomotionBlendTree(Dictionary<string, AnimationClip> clips)
        {
            var tree = new BlendTree
            {
                name = "Locomocao",
                blendType = BlendTreeType.Simple1D,
                blendParameter = "Speed",
                useAutomaticThresholds = false
            };

            var children = new List<ChildMotion>();

            var locomotionClips = new[]
            {
                ("Parado", 0f),
                ("Andar", 1.5f),
                ("Trote", 3.5f),
                ("Correr", 6f),
                ("Disparada", 9f)
            };

            foreach (var (name, threshold) in locomotionClips)
            {
                if (clips.TryGetValue(name, out var clip))
                {
                    children.Add(new ChildMotion
                    {
                        motion = clip,
                        threshold = threshold,
                        timeScale = 1f,
                        cycleOffset = 0f
                    });
                }
            }

            tree.children = children.ToArray();
            return tree;
        }

        private static void CreateTransitions(AnimatorStateMachine sm, Dictionary<string, AnimatorState> states)
        {
            var actionStates = new[]
            {
                "ChuteForte", "ChuteColocado", "ChuteRasteiro", "Cavadinha", "Voleio",
                "Cabeceio", "Dominio", "DominioCurto", "Drible", "Arrancada",
                "PuxadaDir", "PuxadaEsq", "PedaladaDir", "PedaladaEsq",
                "FintaCorpoDir", "FintaCorpoEsq",
                "CarrinhoInicio", "Carrinho", "CarrinhoFim",
                "Queda", "QuedaCostas", "Levantar", "CaidoDor",
                "Atingido", "AtingidoCabeca", "Empurrado",
                "PasseCurto", "PasseLongo", "Lateral", "PegarBola", "ColocarBola",
                "Freada", "Comemorar", "ComemorarSim", "Reclamar"
            };

            var locomocao = states["Locomocao"];

            foreach (var stateName in actionStates)
            {
                if (states.TryGetValue(stateName, out var state))
                {
                    var transition = state.AddTransition(locomocao);
                    transition.hasExitTime = true;
                    transition.exitTime = 0.85f;
                    transition.duration = 0.16f;
                    transition.interruptionSource = TransitionInterruptionSource.Destination;
                    transition.canTransitionToSelf = true;
                }
            }

            var locoToLoco = locomocao.AddTransition(locomocao);
            locoToLoco.hasExitTime = true;
            locoToLoco.exitTime = 0.85f;
            locoToLoco.duration = 0.16f;
            locoToLoco.canTransitionToSelf = true;

            if (states.TryGetValue("Parado", out var parado))
            {
                var l2p = locomocao.AddTransition(parado);
                l2p.AddCondition(AnimatorConditionMode.Less, 0.1f, "Speed");
                l2p.duration = 0.2f;

                var p2l = parado.AddTransition(locomocao);
                p2l.AddCondition(AnimatorConditionMode.Greater, 0.15f, "Speed");
                p2l.duration = 0.2f;
            }
        }

        private class StateDef
        {
            public string name;
            public AnimationClip clip;
            public bool isBlendTree;
            public Vector3 position;
            public float speed = 1f;

            public StateDef(string name, AnimationClip clip, bool isBlendTree, Vector3 position, float speed = 1f)
            {
                this.name = name;
                this.clip = clip;
                this.isBlendTree = isBlendTree;
                this.position = position;
                this.speed = speed;
            }
        }
    }
}