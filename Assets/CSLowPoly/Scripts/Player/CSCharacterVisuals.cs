using UnityEngine;

namespace CSLowPoly
{
    /// <summary>
    /// Drives the 6 modular Blender low-poly character parts (Torso, Head, Legs, Arms)
    /// procedurally for smooth running, crouching, aim pitch, death collapse, and world weapon mount.
    /// Zero GC allocations per frame.
    /// </summary>
    public class CSCharacterVisuals : MonoBehaviour
    {
        [Header("Team Model Roots")]
        [SerializeField] private GameObject _ctModelRoot;
        [SerializeField] private GameObject _tModelRoot;

        [Header("3rd-Person Weapon Mount")]
        [SerializeField] private Transform _worldWeaponPivot;

        private struct CharacterParts
        {
            public Transform Root;
            public Transform Torso;
            public Transform Head;
            public Transform LeftLeg;
            public Transform RightLeg;
            public Transform LeftArm;
            public Transform RightArm;
            public Renderer[] Renderers;
            public Vector3 TorsoBasePos;
            public Vector3 HeadBasePos;
            public Vector3 LeftArmBasePos;
            public Vector3 RightArmBasePos;
            public Vector3 LeftLegBasePos;
            public Vector3 RightLegBasePos;
        }

        private CharacterParts _ctParts;
        private CharacterParts _tParts;
        private TeamSide _currentTeam = TeamSide.None;
        private bool _isLocalHidden;
        private float _walkCyclePhase;
        private float _crouchBlend;

        private GameObject[] _worldWeaponInstances;
        private int _activeWorldWeapon = -1;
        private MaterialPropertyBlock _shieldMpb;
        private bool _wasShieldVisualActive;
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private void Awake()
        {
            _shieldMpb = new MaterialPropertyBlock();
            if (_ctModelRoot != null) _ctParts = CacheParts(_ctModelRoot.transform, "SM_Char_CT");
            if (_tModelRoot != null)  _tParts  = CacheParts(_tModelRoot.transform, "SM_Char_T");
        }

        private static CharacterParts CacheParts(Transform root, string prefix)
        {
            var p = new CharacterParts
            {
                Root = root,
                Torso    = FindChildBySuffix(root, "_Torso"),
                Head     = FindChildBySuffix(root, "_Head"),
                LeftLeg  = FindChildBySuffix(root, "_LeftLeg"),
                RightLeg = FindChildBySuffix(root, "_RightLeg"),
                LeftArm  = FindChildBySuffix(root, "_LeftArm"),
                RightArm = FindChildBySuffix(root, "_RightArm"),
                Renderers = root.GetComponentsInChildren<Renderer>(true)
            };
            if (p.Torso != null)    p.TorsoBasePos    = p.Torso.localPosition;
            if (p.Head != null)     p.HeadBasePos     = p.Head.localPosition;
            if (p.LeftArm != null)  p.LeftArmBasePos  = p.LeftArm.localPosition;
            if (p.RightArm != null) p.RightArmBasePos = p.RightArm.localPosition;
            if (p.LeftLeg != null)  p.LeftLegBasePos  = p.LeftLeg.localPosition;
            if (p.RightLeg != null) p.RightLegBasePos = p.RightLeg.localPosition;
            return p;
        }

        private static Transform FindChildBySuffix(Transform parent, string suffix)
        {
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform c = parent.GetChild(i);
                if (c.name.EndsWith(suffix)) return c;
                Transform nested = FindChildBySuffix(c, suffix);
                if (nested != null) return nested;
            }
            return null;
        }

        public void InitializeWorldWeapons(WeaponDatabaseSO db)
        {
            if (_worldWeaponPivot == null || db == null || _worldWeaponInstances != null) return;

            int count = db.Count;
            _worldWeaponInstances = new GameObject[count];
            for (int i = 0; i < count; i++)
            {
                WeaponDataSO data = db.GetBySlot(i);
                if (data == null || data.WeaponModelPrefab == null) continue;

                GameObject inst = Instantiate(data.WeaponModelPrefab, _worldWeaponPivot);
                inst.name = $"WorldWeapon_{data.WeaponId}";
                inst.transform.localPosition = data.WorldModelOffset;
                inst.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                inst.transform.localScale = Vector3.one;
                inst.SetActive(false);
                _worldWeaponInstances[i] = inst;
            }
        }

        public void SetTeamAndVisibility(TeamSide team, bool hideForLocalPlayer, bool isAlive)
        {
            _currentTeam = team;
            _isLocalHidden = hideForLocalPlayer;

            bool showCT = !hideForLocalPlayer && isAlive && team == TeamSide.CT;
            bool showT  = !hideForLocalPlayer && isAlive && team == TeamSide.T;

            if (_ctModelRoot != null) _ctModelRoot.SetActive(team == TeamSide.CT && isAlive);
            if (_tModelRoot != null)  _tModelRoot.SetActive(team == TeamSide.T && isAlive);

            // Keep colliders active if needed, only toggle visual renderers for local player
            SetRenderersEnabled(_ctParts.Renderers, showCT);
            SetRenderersEnabled(_tParts.Renderers, showT);

            if (_worldWeaponPivot != null)
            {
                _worldWeaponPivot.gameObject.SetActive(!hideForLocalPlayer && isAlive);
            }
        }

        private static void SetRenderersEnabled(Renderer[] renderers, bool enabled)
        {
            if (renderers == null) return;
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null) renderers[i].enabled = enabled;
            }
        }

        public void SetActiveWorldWeapon(int slotIndex)
        {
            if (_worldWeaponInstances == null) return;
            if (_activeWorldWeapon == slotIndex) return;
            _activeWorldWeapon = slotIndex;

            for (int i = 0; i < _worldWeaponInstances.Length; i++)
            {
                if (_worldWeaponInstances[i] != null)
                {
                    _worldWeaponInstances[i].SetActive(i == slotIndex);
                }
            }
        }

        public void UpdateProceduralPose(float horizontalSpeed, bool isCrouching, float aimPitchDeg, bool isGrounded, float dt)
        {
            if (_isLocalHidden || _currentTeam == TeamSide.None) return;

            CharacterParts parts = _currentTeam == TeamSide.CT ? _ctParts : _tParts;
            if (parts.Root == null) return;

            float targetCrouch = isCrouching ? 1f : 0f;
            _crouchBlend = Mathf.MoveTowards(_crouchBlend, targetCrouch, dt * 10f);

            if (isGrounded && horizontalSpeed > 0.25f)
            {
                _walkCyclePhase += dt * (4.5f + horizontalSpeed * 1.45f);
            }
            else
            {
                _walkCyclePhase = Mathf.MoveTowards(_walkCyclePhase, 0f, dt * 8f);
            }

            float swing = (isGrounded && horizontalSpeed > 0.25f)
                ? Mathf.Sin(_walkCyclePhase) * Mathf.Clamp01(horizontalSpeed / 5.5f) * 32f
                : (isGrounded ? 0f : 18f);

            float crouchDrop = _crouchBlend * 0.42f;
            float bob = (isGrounded && horizontalSpeed > 0.25f) ? Mathf.Abs(Mathf.Cos(_walkCyclePhase)) * 0.035f : 0f;

            if (parts.Torso != null)
            {
                parts.Torso.localPosition = parts.TorsoBasePos + new Vector3(0f, -crouchDrop + bob, 0f);
                parts.Torso.localRotation = Quaternion.Euler(_crouchBlend * 12f, 0f, 0f);
            }

            if (parts.Head != null)
            {
                parts.Head.localPosition = parts.HeadBasePos + new Vector3(0f, -crouchDrop + bob, 0f);
                // Model root is rotated 180 on Y, so local X pitch mirrors aim pitch cleanly
                parts.Head.localRotation = Quaternion.Euler(Mathf.Clamp(-aimPitchDeg * 0.65f, -45f, 45f), 0f, 0f);
            }

            if (parts.LeftLeg != null)
            {
                parts.LeftLeg.localPosition = parts.LeftLegBasePos + new Vector3(0f, -crouchDrop * 0.65f, 0f);
                parts.LeftLeg.localRotation = Quaternion.Euler(swing - _crouchBlend * 28f, 0f, 0f);
            }

            if (parts.RightLeg != null)
            {
                parts.RightLeg.localPosition = parts.RightLegBasePos + new Vector3(0f, -crouchDrop * 0.65f, 0f);
                parts.RightLeg.localRotation = Quaternion.Euler(-swing - _crouchBlend * 28f, 0f, 0f);
            }

            float armPitch = Mathf.Clamp(-aimPitchDeg * 0.7f, -55f, 55f);
            if (parts.LeftArm != null)
            {
                parts.LeftArm.localPosition = parts.LeftArmBasePos + new Vector3(0f, -crouchDrop + bob, 0f);
                parts.LeftArm.localRotation = Quaternion.Euler(armPitch - 25f, 0f, 0f);
            }

            if (parts.RightArm != null)
            {
                parts.RightArm.localPosition = parts.RightArmBasePos + new Vector3(0f, -crouchDrop + bob, 0f);
                parts.RightArm.localRotation = Quaternion.Euler(armPitch - 25f, 0f, 0f);
            }

            if (_worldWeaponPivot != null)
            {
                _worldWeaponPivot.localPosition = new Vector3(0.20f, 1.24f - crouchDrop + bob, 0.36f);
                _worldWeaponPivot.localRotation = Quaternion.Euler(Mathf.Clamp(aimPitchDeg * 0.75f, -60f, 60f), 0f, 0f);
            }
        }

        /// <summary>
        /// Zero-allocation MaterialPropertyBlock rim/emission pulse showing 2s Spawn Protection to remote players.
        /// </summary>
        public void UpdateSpawnShieldVisual(bool hasShield)
        {
            if (_isLocalHidden || _currentTeam == TeamSide.None) return;
            if (!hasShield && !_wasShieldVisualActive) return;

            CharacterParts parts = _currentTeam == TeamSide.CT ? _ctParts : _tParts;
            if (parts.Renderers == null) return;

            _wasShieldVisualActive = hasShield;
            if (hasShield)
            {
                float pulse = 0.25f + 0.35f * Mathf.Abs(Mathf.Sin(Time.time * 10f));
                Color c = _currentTeam == TeamSide.CT
                    ? new Color(0.20f, 0.72f, 1.00f) * pulse
                    : new Color(1.00f, 0.55f, 0.18f) * pulse;
                _shieldMpb.SetColor(EmissionColorId, c);
                for (int i = 0; i < parts.Renderers.Length; i++)
                {
                    if (parts.Renderers[i] != null) parts.Renderers[i].SetPropertyBlock(_shieldMpb);
                }
            }
            else
            {
                for (int i = 0; i < parts.Renderers.Length; i++)
                {
                    if (parts.Renderers[i] != null) parts.Renderers[i].SetPropertyBlock(null);
                }
            }
        }
    }
}
