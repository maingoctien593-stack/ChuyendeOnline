using UnityEngine;

namespace CSLowPoly
{
    public enum ImpactSurfaceType : byte
    {
        Stone = 0,
        Wood = 1,
        Flesh = 2
    }

    /// <summary>
    /// High-performance pre-warmed Object Pool for all CS 1.6 combat VFX:
    /// - Animated streaking Bullet Tracers (28 pooled)
    /// - Procedural Star-Burst Muzzle Flashes with dynamic light cap (8 pooled)
    /// - Surface-aware Impact Spark / Wood / Blood Bursts (24 pooled, strict overdraw cap)
    /// - Persistent Bullet Hole Decals (48 pooled ring buffer, zero Z-fighting)
    /// - Ballistic Brass Shell Casings (24 pooled, pure math physics, zero Rigidbodies)
    /// Zero Instantiate/Destroy calls during gameplay.
    /// </summary>
    public class VfxPoolManager : MonoBehaviour
    {
        public static VfxPoolManager Instance { get; private set; }

        private const int TracerPoolSize = 28;
        private const int ImpactPoolSize = 24;
        private const int DecalPoolSize  = 48;
        private const int FlashPoolSize  = 8;
        private const int ShellPoolSize  = 24;
        private const int MaxActiveFlashLights = 2;

        private struct TracerItem
        {
            public LineRenderer Line;
            public Vector3 StartPos;
            public Vector3 EndPos;
            public float Timer;
            public float Duration;
            public bool Active;
        }

        private struct ImpactItem
        {
            public Transform Root;
            public ParticleSystem Particles;
            public ParticleSystemRenderer ParticleRenderer;
            public float Timer;
            public bool Active;
        }

        private struct DecalItem
        {
            public Transform Root;
            public MeshRenderer Renderer;
            public float Timer;
            public bool Active;
        }

        private struct FlashItem
        {
            public Transform Root;
            public Light FlashLight;
            public float Timer;
            public bool Active;
        }

        private struct ShellItem
        {
            public Transform Root;
            public Vector3 Velocity;
            public Vector3 SpinEuler;
            public float FloorY;
            public float Timer;
            public bool Active;
        }

        private TracerItem[] _tracers;
        private int _tracerCursor;

        private ImpactItem[] _impacts;
        private int _impactCursor;

        private DecalItem[] _decals;
        private int _decalCursor;

        private FlashItem[] _flashes;
        private int _flashCursor;

        private ShellItem[] _shells;
        private int _shellCursor;

        private Material _tracerMat;
        private Material _sparkMat;
        private Material _woodMat;
        private Material _bloodMat;
        private Material _decalStoneMat;
        private Material _decalWoodMat;
        private Material _flashMat;
        private Material _brassMat;

        private Mesh _starFlashMesh;
        private Mesh _shellMesh;
        private Mesh _decalQuadMesh;

        private int _activeVfxCount;
        public int ActiveVfxCount => _activeVfxCount;

        private static readonly Color TracerHeadColor = new Color(1.00f, 0.96f, 0.65f, 0.95f);
        private static readonly Color TracerTailColor = new Color(1.00f, 0.68f, 0.22f, 0.05f);

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            CreateMaterials();
            BuildProceduralMeshes();
            PrewarmTracers();
            PrewarmImpacts();
            PrewarmDecals();
            PrewarmFlashes();
            PrewarmShells();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_starFlashMesh != null) Destroy(_starFlashMesh);
            if (_shellMesh != null) Destroy(_shellMesh);
            if (_decalQuadMesh != null) Destroy(_decalQuadMesh);
        }

        private void CreateMaterials()
        {
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlit == null) unlit = Shader.Find("Sprites/Default");
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null) lit = unlit;

            _tracerMat = new Material(unlit);
            _tracerMat.SetColor("_BaseColor", new Color(1f, 0.92f, 0.52f, 1f));

            _sparkMat = new Material(unlit);
            _sparkMat.SetColor("_BaseColor", new Color(1f, 0.84f, 0.34f, 1f));

            _woodMat = new Material(unlit);
            _woodMat.SetColor("_BaseColor", new Color(0.66f, 0.44f, 0.22f, 1f));

            _bloodMat = new Material(unlit);
            _bloodMat.SetColor("_BaseColor", new Color(0.86f, 0.11f, 0.09f, 1f));

            _decalStoneMat = new Material(unlit);
            _decalStoneMat.SetColor("_BaseColor", new Color(0.09f, 0.09f, 0.10f, 1f));

            _decalWoodMat = new Material(unlit);
            _decalWoodMat.SetColor("_BaseColor", new Color(0.18f, 0.11f, 0.06f, 1f));

            _flashMat = new Material(unlit);
            _flashMat.SetColor("_BaseColor", new Color(1f, 0.88f, 0.38f, 1f));

            _brassMat = new Material(lit);
            _brassMat.SetColor("_BaseColor", new Color(0.85f, 0.68f, 0.24f, 1f));
            _brassMat.SetFloat("_Metallic", 0.85f);
            _brassMat.SetFloat("_Smoothness", 0.72f);
        }

        private void BuildProceduralMeshes()
        {
            // 1. Crisp 3-fin low-poly star muzzle flash mesh (zero primitive spheres!)
            _starFlashMesh = new Mesh { name = "Proc_MuzzleFlashStar" };
            var verts = new Vector3[]
            {
                // Forward spike pyramid + 4 radial fins
                new Vector3( 0.00f,  0.00f,  0.24f), // 0 tip
                new Vector3( 0.00f,  0.00f, -0.02f), // 1 base
                new Vector3( 0.11f,  0.00f,  0.05f), // 2 right
                new Vector3(-0.11f,  0.00f,  0.05f), // 3 left
                new Vector3( 0.00f,  0.11f,  0.05f), // 4 top
                new Vector3( 0.00f, -0.11f,  0.05f), // 5 bottom
                new Vector3( 0.07f,  0.07f,  0.09f), // 6 diag TR
                new Vector3(-0.07f, -0.07f,  0.09f), // 7 diag BL
                new Vector3(-0.07f,  0.07f,  0.09f), // 8 diag TL
                new Vector3( 0.07f, -0.07f,  0.09f), // 9 diag BR
            };
            var tris = new int[]
            {
                // Cross fin H (double-sided)
                0, 2, 1,  0, 1, 2,  0, 1, 3,  0, 3, 1,
                // Cross fin V (double-sided)
                0, 4, 1,  0, 1, 4,  0, 1, 5,  0, 5, 1,
                // Diagonal fins (double-sided)
                0, 6, 1,  0, 1, 6,  0, 1, 7,  0, 7, 1,
                0, 8, 1,  0, 1, 8,  0, 1, 9,  0, 9, 1
            };
            _starFlashMesh.vertices = verts;
            _starFlashMesh.triangles = tris;
            _starFlashMesh.RecalculateNormals();

            // 2. Low-poly hexagonal brass shell casing
            _shellMesh = new Mesh { name = "Proc_BrassShell" };
            const float r = 0.0065f;
            const float hl = 0.022f;
            var sv = new Vector3[12];
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI / 3f;
                float x = Mathf.Cos(a) * r;
                float y = Mathf.Sin(a) * r;
                sv[i]     = new Vector3(x, y, -hl);
                sv[i + 6] = new Vector3(x, y,  hl);
            }
            var st = new int[36];
            int k = 0;
            for (int i = 0; i < 6; i++)
            {
                int j = (i + 1) % 6;
                st[k++] = i;     st[k++] = j;     st[k++] = j + 6;
                st[k++] = i;     st[k++] = j + 6; st[k++] = i + 6;
            }
            _shellMesh.vertices = sv;
            _shellMesh.triangles = st;
            _shellMesh.RecalculateNormals();

            // 3. Octagonal crisp bullet-hole decal mesh
            _decalQuadMesh = new Mesh { name = "Proc_BulletHoleOct" };
            var dv = new Vector3[9];
            dv[0] = Vector3.zero;
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI * 0.25f;
                float rad = (i % 2 == 0) ? 0.048f : 0.036f;
                dv[i + 1] = new Vector3(Mathf.Cos(a) * rad, Mathf.Sin(a) * rad, 0f);
            }
            var dt = new int[24];
            for (int i = 0; i < 8; i++)
            {
                dt[i * 3 + 0] = 0;
                dt[i * 3 + 1] = ((i + 1) % 8) + 1;
                dt[i * 3 + 2] = i + 1;
            }
            _decalQuadMesh.vertices = dv;
            _decalQuadMesh.triangles = dt;
            _decalQuadMesh.RecalculateNormals();
        }

        private void PrewarmTracers()
        {
            _tracers = new TracerItem[TracerPoolSize];
            for (int i = 0; i < TracerPoolSize; i++)
            {
                var go = new GameObject($"PooledTracer_{i}");
                go.transform.SetParent(transform, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.positionCount = 2;
                lr.startWidth = 0.010f;
                lr.endWidth = 0.024f;
                lr.material = _tracerMat;
                lr.startColor = TracerTailColor;
                lr.endColor = TracerHeadColor;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lr.receiveShadows = false;
                lr.enabled = false;
                _tracers[i] = new TracerItem { Line = lr, Active = false };
            }
        }

        private void PrewarmImpacts()
        {
            _impacts = new ImpactItem[ImpactPoolSize];
            for (int i = 0; i < ImpactPoolSize; i++)
            {
                var go = new GameObject($"PooledImpact_{i}");
                go.transform.SetParent(transform, false);

                var ps = go.AddComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                main.playOnAwake = false;
                main.loop = false;
                main.duration = 0.24f;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.09f, 0.24f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(2.4f, 6.2f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.065f);
                main.gravityModifier = 1.05f;
                main.maxParticles = 12; // Strict vfx-realtime overdraw cap
                main.simulationSpace = ParticleSystemSimulationSpace.World;

                var emission = ps.emission;
                emission.enabled = true;
                emission.rateOverTime = 0f;
                emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 8) });

                var shape = ps.shape;
                shape.shapeType = ParticleSystemShapeType.Cone;
                shape.angle = 36f;
                shape.radius = 0.03f;

                var psr = go.GetComponent<ParticleSystemRenderer>();
                psr.sharedMaterial = _sparkMat;
                psr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                psr.receiveShadows = false;

                go.SetActive(false);
                _impacts[i] = new ImpactItem
                {
                    Root = go.transform,
                    Particles = ps,
                    ParticleRenderer = psr,
                    Active = false
                };
            }
        }

        private void PrewarmDecals()
        {
            _decals = new DecalItem[DecalPoolSize];
            for (int i = 0; i < DecalPoolSize; i++)
            {
                var go = new GameObject($"PooledDecal_{i}");
                go.transform.SetParent(transform, false);
                var mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = _decalQuadMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _decalStoneMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                go.SetActive(false);
                _decals[i] = new DecalItem { Root = go.transform, Renderer = mr, Active = false };
            }
        }

        private void PrewarmFlashes()
        {
            _flashes = new FlashItem[FlashPoolSize];
            for (int i = 0; i < FlashPoolSize; i++)
            {
                var go = new GameObject($"PooledMuzzleFlash_{i}");
                go.transform.SetParent(transform, false);
                var mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = _starFlashMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _flashMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;

                Light lt = null;
                if (i < MaxActiveFlashLights)
                {
                    lt = go.AddComponent<Light>();
                    lt.type = LightType.Point;
                    lt.color = new Color(1f, 0.78f, 0.36f);
                    lt.intensity = 3.2f;
                    lt.range = 4.5f;
                    lt.shadows = LightShadows.None;
                }

                go.SetActive(false);
                _flashes[i] = new FlashItem { Root = go.transform, FlashLight = lt, Active = false };
            }
        }

        private void PrewarmShells()
        {
            _shells = new ShellItem[ShellPoolSize];
            for (int i = 0; i < ShellPoolSize; i++)
            {
                var go = new GameObject($"PooledShell_{i}");
                go.transform.SetParent(transform, false);
                var mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = _shellMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _brassMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                go.SetActive(false);
                _shells[i] = new ShellItem { Root = go.transform, Active = false };
            }
        }

        // ---------------- Public Spawn API (Zero Allocations) ----------------

        public void SpawnTracer(Vector3 start, Vector3 end)
        {
            ref TracerItem item = ref _tracers[_tracerCursor];
            _tracerCursor = (_tracerCursor + 1) % TracerPoolSize;

            item.StartPos = start;
            item.EndPos = end;
            item.Line.SetPosition(0, start);
            item.Line.SetPosition(1, Vector3.Lerp(start, end, 0.35f));
            item.Line.startWidth = 0.010f;
            item.Line.endWidth = 0.025f;
            item.Line.enabled = true;
            item.Duration = 0.068f;
            item.Timer = item.Duration;
            item.Active = true;
        }

        public void SpawnImpact(Vector3 point, Vector3 normal, ImpactSurfaceType surface)
        {
            ref ImpactItem item = ref _impacts[_impactCursor];
            _impactCursor = (_impactCursor + 1) % ImpactPoolSize;

            Vector3 safeNormal = normal.sqrMagnitude > 0.0001f ? normal.normalized : Vector3.up;
            item.Root.SetPositionAndRotation(point + safeNormal * 0.01f, Quaternion.LookRotation(safeNormal));
            item.Root.gameObject.SetActive(true);

            switch (surface)
            {
                case ImpactSurfaceType.Flesh:
                    item.ParticleRenderer.sharedMaterial = _bloodMat;
                    break;
                case ImpactSurfaceType.Wood:
                    item.ParticleRenderer.sharedMaterial = _woodMat;
                    break;
                default:
                    item.ParticleRenderer.sharedMaterial = _sparkMat;
                    break;
            }

            item.Particles.Clear();
            item.Particles.Play();
            item.Timer = 0.30f;
            item.Active = true;

            if (surface != ImpactSurfaceType.Flesh)
            {
                SpawnBulletDecal(point, safeNormal, surface);
            }
        }

        // Backwards-compatible overload
        public void SpawnImpact(Vector3 point, Vector3 normal, bool isFlesh)
        {
            SpawnImpact(point, normal, isFlesh ? ImpactSurfaceType.Flesh : ImpactSurfaceType.Stone);
        }

        private void SpawnBulletDecal(Vector3 point, Vector3 normal, ImpactSurfaceType surface)
        {
            ref DecalItem d = ref _decals[_decalCursor];
            _decalCursor = (_decalCursor + 1) % DecalPoolSize;

            // Tiny progressive normal offset prevents Z-fighting on overlapping decals
            float zOff = 0.012f + (_decalCursor % 8) * 0.0006f;
            Quaternion lookRot = Quaternion.LookRotation(-normal);
            Quaternion randRoll = Quaternion.AngleAxis(Random.Range(0f, 360f), Vector3.forward);
            d.Root.SetPositionAndRotation(point + normal * zOff, lookRot * randRoll);
            float scale = Random.Range(0.85f, 1.25f);
            d.Root.localScale = new Vector3(scale, scale, 1f);
            d.Renderer.sharedMaterial = surface == ImpactSurfaceType.Wood ? _decalWoodMat : _decalStoneMat;
            d.Root.gameObject.SetActive(true);
            d.Timer = 14.0f;
            d.Active = true;
        }

        public void SpawnMuzzleFlash(Vector3 position, Quaternion rotation)
        {
            ref FlashItem item = ref _flashes[_flashCursor];
            _flashCursor = (_flashCursor + 1) % FlashPoolSize;

            Quaternion spin = Quaternion.AngleAxis(Random.Range(0f, 360f), Vector3.forward);
            item.Root.SetPositionAndRotation(position, rotation * spin);
            float s = Random.Range(0.85f, 1.25f);
            item.Root.localScale = new Vector3(s, s, s);
            item.Root.gameObject.SetActive(true);
            item.Timer = 0.042f;
            item.Active = true;
        }

        public void SpawnShellCasing(Vector3 ejectionPos, Vector3 rightDir, Vector3 upDir, float floorY)
        {
            ref ShellItem s = ref _shells[_shellCursor];
            _shellCursor = (_shellCursor + 1) % ShellPoolSize;

            s.Root.SetPositionAndRotation(ejectionPos, Random.rotation);
            s.Root.gameObject.SetActive(true);
            s.Velocity = rightDir * Random.Range(1.6f, 2.5f) + upDir * Random.Range(1.2f, 2.0f);
            s.SpinEuler = new Vector3(Random.Range(-540f, 540f), Random.Range(-540f, 540f), Random.Range(-540f, 540f));
            s.FloorY = floorY + 0.015f;
            s.Timer = 1.6f;
            s.Active = true;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            int activeCount = 0;

            for (int i = 0; i < TracerPoolSize; i++)
            {
                if (!_tracers[i].Active) continue;
                _tracers[i].Timer -= dt;
                if (_tracers[i].Timer <= 0f)
                {
                    _tracers[i].Line.enabled = false;
                    _tracers[i].Active = false;
                }
                else
                {
                    activeCount++;
                    float progress = 1f - (_tracers[i].Timer / _tracers[i].Duration);
                    float tailT = Mathf.Clamp01(progress * 1.15f - 0.15f);
                    float headT = Mathf.Clamp01(0.35f + progress * 0.90f);
                    _tracers[i].Line.SetPosition(0, Vector3.Lerp(_tracers[i].StartPos, _tracers[i].EndPos, tailT));
                    _tracers[i].Line.SetPosition(1, Vector3.Lerp(_tracers[i].StartPos, _tracers[i].EndPos, headT));
                    float fade = 1f - progress;
                    _tracers[i].Line.endWidth = 0.025f * fade;
                }
            }

            for (int i = 0; i < ImpactPoolSize; i++)
            {
                if (!_impacts[i].Active) continue;
                _impacts[i].Timer -= dt;
                if (_impacts[i].Timer <= 0f)
                {
                    _impacts[i].Root.gameObject.SetActive(false);
                    _impacts[i].Active = false;
                }
                else
                {
                    activeCount++;
                }
            }

            for (int i = 0; i < DecalPoolSize; i++)
            {
                if (!_decals[i].Active) continue;
                _decals[i].Timer -= dt;
                if (_decals[i].Timer <= 0f)
                {
                    _decals[i].Root.gameObject.SetActive(false);
                    _decals[i].Active = false;
                }
                else
                {
                    activeCount++;
                }
            }

            for (int i = 0; i < FlashPoolSize; i++)
            {
                if (!_flashes[i].Active) continue;
                _flashes[i].Timer -= dt;
                if (_flashes[i].Timer <= 0f)
                {
                    _flashes[i].Root.gameObject.SetActive(false);
                    _flashes[i].Active = false;
                }
                else
                {
                    activeCount++;
                }
            }

            for (int i = 0; i < ShellPoolSize; i++)
            {
                if (!_shells[i].Active) continue;
                _shells[i].Timer -= dt;
                if (_shells[i].Timer <= 0f)
                {
                    _shells[i].Root.gameObject.SetActive(false);
                    _shells[i].Active = false;
                }
                else
                {
                    activeCount++;
                    _shells[i].Velocity.y -= 13.5f * dt;
                    Vector3 pos = _shells[i].Root.position + _shells[i].Velocity * dt;
                    if (pos.y <= _shells[i].FloorY)
                    {
                        pos.y = _shells[i].FloorY;
                        _shells[i].Velocity.y = Mathf.Abs(_shells[i].Velocity.y) * 0.35f;
                        _shells[i].Velocity.x *= 0.65f;
                        _shells[i].Velocity.z *= 0.65f;
                        _shells[i].SpinEuler *= 0.5f;
                    }
                    _shells[i].Root.position = pos;
                    _shells[i].Root.Rotate(_shells[i].SpinEuler * dt, Space.Self);
                }
            }

            _activeVfxCount = activeCount;
        }
    }
}
