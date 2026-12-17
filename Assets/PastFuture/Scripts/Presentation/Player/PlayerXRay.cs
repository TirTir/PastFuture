using System.Collections.Generic;
using PastFuture.Application.Abilities;
using PastFuture.Application.Commands;
using PastFuture.Application.Entities;
using PastFuture.Application.Knowledge;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.UnityAdapters.Entities;
using PastFuture.UnityAdapters.Items;

namespace PastFuture.Presentation.Player
{
    /// <summary>
    /// The player's x-ray sight (AB_002, ADR-614): F starts or ends it with a Command, and while the world has one this
    /// draws the hidden items and people as see-through silhouettes. The silhouettes name nothing and store nothing.
    /// </summary>
    [UnityEngine.DisallowMultipleComponent]
    public sealed class PlayerXRay : UnityEngine.MonoBehaviour
    {
        private static readonly UnityEngine.Color ItemColor = new UnityEngine.Color(0.3f, 0.9f, 1f, 0.45f);
        private static readonly UnityEngine.Color PersonColor = new UnityEngine.Color(1f, 0.75f, 0.3f, 0.45f);

        private readonly List<EntityId> _items = new List<EntityId>();
        private readonly List<EntityId> _people = new List<EntityId>();
        private readonly List<EntityId> _outlined = new List<EntityId>();
        private readonly List<UnityEngine.MeshFilter> _meshes = new List<UnityEngine.MeshFilter>();
        private readonly List<UnityEngine.MeshRenderer> _silhouettes = new List<UnityEngine.MeshRenderer>();
        private readonly Dictionary<UnityEngine.Mesh, UnityEngine.Mesh> _shapes = new Dictionary<UnityEngine.Mesh, UnityEngine.Mesh>();
        private int _used;
        private XRayService _xray;
        private IEntityPresentationRegistry _registry;
        private IGameplayPauseState _pause;
        private FirstPersonPlayerRig _rig;
        private PlayerLoopControls _loops;
        private EntityView _actor;
        private UnityEngine.Camera _camera;
        private UnityEngine.Material _itemMaterial;
        private UnityEngine.Material _personMaterial;
        private CommandId _pending;
        private long _shown;

        /// <summary>What the last frame outlined.</summary>
        public IReadOnlyList<EntityId> Outlined => _outlined;

        public CommandReceipt LastReceipt { get; private set; }

        public string LastNotice { get; private set; }

        /// <summary>Grows with every new notice, also when its text repeats.</summary>
        public int NoticeSequence { get; private set; }

        public void Initialize(XRayService xray, IEntityPresentationRegistry registry, IGameplayPauseState pause)
        {
            _xray = xray;
            _registry = registry;
            _pause = pause;
            _rig = GetComponent<FirstPersonPlayerRig>();
            _loops = GetComponent<PlayerLoopControls>();
            _actor = GetComponent<EntityView>();
            _camera = GetComponentInChildren<UnityEngine.Camera>(true);
            _pending = CommandId.None;
            LastReceipt = null;
            _shown = 0;
            _outlined.Clear();
        }

        private void Update()
        {
            if (_xray == null)
            {
                return;
            }

            FinishPending();
            ShowChange();
            if (_pending.IsValid || !CanAct() || !_rig.AbilityPressedThisFrame || !_xray.IsAvailable)
            {
                return;
            }

            var vision = _xray.Active;
            if (vision == null)
            {
                Submit(_xray.Begin(_actor.EntityId));
            }
            else if (!vision.IsInitial)
            {
                Submit(_xray.Stop(_actor.EntityId, vision.Id));
            }
        }

        private void LateUpdate()
        {
            _outlined.Clear();
            _used = 0;
            OutlineHidden();
            HideUnusedSilhouettes();
        }

        private void OutlineHidden()
        {
            if (_xray?.Active == null || _pause?.IsPaused == true || !EnsureMaterials())
            {
                return;
            }

            _xray.CollectTargets(_items, _people);
            foreach (var item in _items)
            {
                Outline(item, _itemMaterial);
            }

            foreach (var person in _people)
            {
                Outline(person, _personMaterial);
            }
        }

        private void OnDestroy()
        {
            Destroy(_itemMaterial);
            Destroy(_personMaterial);
            foreach (var shape in _shapes.Values)
            {
                Destroy(shape);
            }
        }

        private void Outline(EntityId id, UnityEngine.Material material)
        {
            if (!_registry.TryGetPresentation(id, out var presentation) || !(presentation is EntityView view) || view == null)
            {
                return;
            }

            _meshes.Clear();
            view.GetComponentsInChildren(_meshes);
            if (_meshes.Count == 0)
            {
                return;
            }

            var bounds = _meshes[0].GetComponent<UnityEngine.Renderer>().bounds;
            for (var i = 1; i < _meshes.Count; i++)
            {
                bounds.Encapsulate(_meshes[i].GetComponent<UnityEngine.Renderer>().bounds);
            }

            if (!XRayProbe.IsSeenThrough(_camera.transform.position, bounds.center, view.transform, transform))
            {
                return;
            }

            _outlined.Add(id);
            foreach (var filter in _meshes)
            {
                ShowSilhouette(filter, material);
            }
        }

        /// <summary>A reused renderer of the same shape at the same place, without a collider.</summary>
        private void ShowSilhouette(UnityEngine.MeshFilter source, UnityEngine.Material material)
        {
            if (_used == _silhouettes.Count)
            {
                var created = new UnityEngine.GameObject("XRaySilhouette");
                created.transform.SetParent(transform, false);
                created.AddComponent<UnityEngine.MeshFilter>();
                var added = created.AddComponent<UnityEngine.MeshRenderer>();
                added.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                added.receiveShadows = false;
                _silhouettes.Add(added);
            }

            if (!_shapes.TryGetValue(source.sharedMesh, out var shape))
            {
                _shapes.Add(source.sharedMesh, shape = WhiteVertexMesh.CopyOf(source.sharedMesh));
            }

            var renderer = _silhouettes[_used++];
            renderer.GetComponent<UnityEngine.MeshFilter>().sharedMesh = shape;
            renderer.sharedMaterial = material;
            renderer.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
            renderer.transform.localScale = source.transform.lossyScale;
            renderer.gameObject.SetActive(true);
        }

        private void HideUnusedSilhouettes()
        {
            for (var i = _used; i < _silhouettes.Count; i++)
            {
                _silhouettes[i].gameObject.SetActive(false);
            }
        }

        /// <summary>Unity's built-in flat colour shader, set to ignore depth so that walls do not hide it.</summary>
        private bool EnsureMaterials()
        {
            if (_itemMaterial != null)
            {
                return true;
            }

            var shader = UnityEngine.Shader.Find("Hidden/Internal-Colored");
            if (shader == null)
            {
                UnityEngine.Debug.LogError("[PastFuture] The x-ray shader is missing.");
                enabled = false;
                return false;
            }

            _itemMaterial = CreateMaterial(shader, ItemColor);
            _personMaterial = CreateMaterial(shader, PersonColor);
            return true;
        }

        private static UnityEngine.Material CreateMaterial(UnityEngine.Shader shader, UnityEngine.Color color)
        {
            var material = new UnityEngine.Material(shader) { color = color, renderQueue = (int)UnityEngine.Rendering.RenderQueue.Overlay };
            material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Back);
            material.SetInt("_ZWrite", 0);
            material.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
            return material;
        }

        private bool CanAct() => _pause?.IsPaused != true && _rig != null && !_rig.IsStreamingInputBlocked && !_rig.IsNotebookInputBlocked
            && !_rig.IsInputResumePending && (_loops == null || !_loops.IsAskingToRestart);

        private void Submit(CommandSubmission submission) => _pending = submission.IsAccepted ? submission.Id : CommandId.None;

        private void FinishPending()
        {
            if (!_pending.IsValid || _xray.IsPending(_pending))
            {
                return;
            }

            if (_xray.TryGetReceipt(_pending, out var receipt))
            {
                LastReceipt = receipt;
                if (!receipt.IsCompleted)
                {
                    Notice("지금은 투시를 사용할 수 없습니다.");
                }
            }

            _pending = CommandId.None;
        }

        private void ShowChange()
        {
            if (!_xray.IsActive)
            {
                return;
            }

            var vision = _xray.Active;
            var id = vision?.Id ?? 0;
            if (id == _shown)
            {
                return;
            }

            _shown = id;
            Notice(vision == null ? "투시가 끝났습니다." : vision.IsInitial ? "첫 투시 · 가려진 것들이 잠시 비쳐 보입니다." : "투시를 시작했습니다.");
        }

        private void Notice(string text)
        {
            LastNotice = text;
            NoticeSequence++;
        }
    }
}
