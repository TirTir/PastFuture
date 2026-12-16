using System.Collections.Generic;
using PastFuture.Application.Abilities;
using PastFuture.Application.Commands;
using PastFuture.Application.Knowledge;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.World;
using PastFuture.UnityAdapters.Entities;

namespace PastFuture.Presentation.Player
{
    /// <summary>
    /// The player's sight of the past (AB_003, ADR-616): F submits a look at this place, and while an afterimage is visible
    /// this draws a faded figure where the person stood. The figure has no collider and names nothing.
    /// </summary>
    [UnityEngine.DisallowMultipleComponent]
    public sealed class PlayerRetrocognition : UnityEngine.MonoBehaviour
    {
        private static readonly UnityEngine.Color FigureColor = new UnityEngine.Color(0.85f, 0.8f, 0.65f, 0.5f);

        private readonly List<WorldPosition> _places = new List<WorldPosition>();
        private readonly List<UnityEngine.GameObject> _figures = new List<UnityEngine.GameObject>();
        private RetrocognitionService _past;
        private IGameplayPauseState _pause;
        private FirstPersonPlayerRig _rig;
        private PlayerLoopControls _loops;
        private EntityView _actor;
        private UnityEngine.Material _material;
        private UnityEngine.Mesh _mesh;
        private CommandId _pending;
        private int _shown;

        /// <summary>Where the last frame drew figures.</summary>
        public IReadOnlyList<WorldPosition> Drawn => _places;

        public CommandReceipt LastReceipt { get; private set; }

        public string LastNotice { get; private set; }

        /// <summary>Grows with every new notice, also when its text repeats.</summary>
        public int NoticeSequence { get; private set; }

        public void Initialize(RetrocognitionService past, IGameplayPauseState pause)
        {
            _past = past;
            _pause = pause;
            _rig = GetComponent<FirstPersonPlayerRig>();
            _loops = GetComponent<PlayerLoopControls>();
            _actor = GetComponent<EntityView>();
            _pending = CommandId.None;
            LastReceipt = null;
            // What was seen before this view existed (a loaded save) is in the notebook and not announced again.
            _shown = past.SeenCount;
        }

        private void Update()
        {
            if (_past == null)
            {
                return;
            }

            FinishPending();
            ShowSeen();
            if (_pending.IsValid || !CanAct() || !_rig.AbilityPressedThisFrame || !_past.IsAvailable)
            {
                return;
            }

            var submission = _past.Observe(_actor.EntityId);
            _pending = submission.IsAccepted ? submission.Id : CommandId.None;
        }

        private void LateUpdate()
        {
            _places.Clear();
            if (_past != null && _pause?.IsPaused != true && EnsureMaterial())
            {
                _past.CollectVisible(_places);
            }

            for (var i = 0; i < _places.Count; i++)
            {
                if (i == _figures.Count)
                {
                    _figures.Add(CreateFigure());
                }

                var place = _places[i];
                _figures[i].transform.SetPositionAndRotation(new UnityEngine.Vector3(place.X, place.Y + 1f, place.Z), UnityEngine.Quaternion.identity);
                _figures[i].SetActive(true);
            }

            for (var i = _places.Count; i < _figures.Count; i++)
            {
                _figures[i].SetActive(false);
            }
        }

        private void OnDestroy()
        {
            Destroy(_material);
            Destroy(_mesh);
        }

        /// <summary>The same capsule body the test NPCs have, without its collider.</summary>
        private UnityEngine.GameObject CreateFigure()
        {
            var figure = UnityEngine.GameObject.CreatePrimitive(UnityEngine.PrimitiveType.Capsule);
            figure.name = "Afterimage";
            var body = figure.GetComponent<UnityEngine.Collider>();
            body.enabled = false;
            Destroy(body);
            var shape = figure.GetComponent<UnityEngine.MeshFilter>();
            shape.sharedMesh = _mesh != null ? _mesh : _mesh = WithWhiteVertices(shape.sharedMesh);
            figure.transform.SetParent(transform, false);
            figure.transform.localScale = new UnityEngine.Vector3(0.7f, 1f, 0.7f);
            var visual = figure.GetComponent<UnityEngine.MeshRenderer>();
            visual.sharedMaterial = _material;
            visual.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            visual.receiveShadows = false;
            return figure;
        }

        /// <summary>
        /// The shader multiplies by the vertex colour. The built-in capsule has none, and what is read then depends on what
        /// was drawn before: the figure was sometimes invisible (ADR-616).
        /// </summary>
        private static UnityEngine.Mesh WithWhiteVertices(UnityEngine.Mesh source)
        {
            var mesh = Instantiate(source);
            var colors = new UnityEngine.Color32[mesh.vertexCount];
            for (var i = 0; i < colors.Length; i++)
            {
                colors[i] = new UnityEngine.Color32(255, 255, 255, 255);
            }

            mesh.colors32 = colors;
            return mesh;
        }

        /// <summary>Unity's built-in flat colour shader; walls and things in front hide the figure as usual.</summary>
        private bool EnsureMaterial()
        {
            if (_material != null)
            {
                return true;
            }

            var shader = UnityEngine.Shader.Find("Hidden/Internal-Colored");
            if (shader == null)
            {
                UnityEngine.Debug.LogError("[PastFuture] The afterimage shader is missing.");
                enabled = false;
                return false;
            }

            _material = new UnityEngine.Material(shader) { color = FigureColor, renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent };
            _material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            _material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            _material.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Back);
            _material.SetInt("_ZWrite", 0);
            _material.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.LessEqual);
            return true;
        }

        private bool CanAct() => _pause?.IsPaused != true && _rig != null && !_rig.IsStreamingInputBlocked && !_rig.IsNotebookInputBlocked
            && !_rig.IsInputResumePending && (_loops == null || !_loops.IsAskingToRestart);

        private void FinishPending()
        {
            if (!_pending.IsValid || _past.IsPending(_pending))
            {
                return;
            }

            if (_past.TryGetReceipt(_pending, out var receipt))
            {
                LastReceipt = receipt;
                if (!receipt.IsCompleted)
                {
                    Notice(receipt.Violation == WorldRuleViolation.NoAfterimageHere ? "이 자리에는 새로 떠오르는 과거가 없습니다."
                        : "지금은 과거를 볼 수 없습니다.");
                }
            }

            _pending = CommandId.None;
        }

        private void ShowSeen()
        {
            if (!_past.IsActive || _past.SeenCount == _shown)
            {
                return;
            }

            _shown = _past.SeenCount;
            var text = _past.LatestText;
            Notice(text == null ? "거울의 잔상 · 눈을 떴을 때 서 있던 자리에 내 모습이 잠시 남아 있습니다." : text + "\n(J 노트에 남았습니다)");
        }

        private void Notice(string text)
        {
            LastNotice = text;
            NoticeSequence++;
        }
    }
}
