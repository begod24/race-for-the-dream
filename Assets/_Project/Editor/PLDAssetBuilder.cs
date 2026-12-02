using System.Collections.Generic;
using System.IO;
using System.Linq;
using PitLaneDreams.Car;
using PitLaneDreams.Livery;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PitLaneDreams.EditorTools
{
    /// <summary>
    /// Turns the Blender exports (ArtSource → Assets/_Project/Art) into ready-to-use Unity assets:
    /// materials, livery atlases, team liveries, palette, prefabs, the crew animator and a showcase scene.
    /// Safe to run again after re-exporting art.
    /// </summary>
    public static class PLDAssetBuilder
    {
        const string Root = "Assets/_Project";
        const string Models = Root + "/Art/Models";
        const string Textures = Root + "/Art/Textures";
        const string LiveryDir = Root + "/Art/Livery";
        const string Materials = Root + "/Art/Materials";
        const string Animations = Root + "/Art/Animations";
        const string DataLivery = Root + "/Data/Livery";
        const string DataTeams = Root + "/Data/Teams";
        const string PrefabCar = Root + "/Prefabs/Car";
        const string PrefabCrew = Root + "/Prefabs/Crew";
        const string PrefabPit = Root + "/Prefabs/PitEquipment";
        const string Scenes = Root + "/Scenes";
        const string EnvModels = Models + "/Environment";
        const string EnvTextures = Textures + "/Env";
        const string PrefabTrack = Root + "/Prefabs/Track";
        const string PrefabGarage = Root + "/Prefabs/Garage";
        const string PrefabTrackside = Root + "/Prefabs/Trackside";

        static readonly string[] LoopingClips = { "Idle", "WheelGun_Kneel", "Jack_Pull", "Tyre_Carry", "Celebrate" };

        [MenuItem("Pit Lane Dreams/Build Art Assets", priority = 0)]
        public static void BuildAll()
        {
            AssetDatabase.Refresh();
            EnsureFolders();
            ConfigureMechanicClips();

            var mCar = Mat("M_Car_Livery", $"{LiveryDir}/T_CarBase_Swoosh.png");
            var mTyres = Mat("M_Tyres", $"{Textures}/T_Tyres.png");
            var mMech = Mat("M_Mechanic", $"{LiveryDir}/T_MechanicBase.png");
            var mProps = Mat("M_Props", $"{LiveryDir}/T_PropsBase.png");

            var laCar = Atlas("LA_Car", "Car", new[] { "Swoosh", "Line", "Rise" });
            var laMech = Atlas("LA_Mechanic", "Mechanic", null);
            var laProps = Atlas("LA_Props", "Props", null);
            Palette();
            var teams = Teams();

            var car = BuildCar(mCar, mTyres, laCar, teams[0]);
            var mech = BuildMechanic(mMech, laMech, teams[0]);
            var props = BuildProps(mProps, laProps, teams[0]);
            BuildShowcase(car, mech, props, teams);
            BuildEnvironment(car, mech, props, teams);

            AssetDatabase.SaveAssets();
            Debug.Log($"[PLD] Built {props.Count} pit-equipment prefabs, car, mechanic, {teams.Count} teams.");
        }

        // ------------------------------------------------------------------ setup
        static void EnsureFolders()
        {
            foreach (var path in new[] { Materials, Animations, DataLivery, DataTeams, PrefabCar, PrefabCrew, PrefabPit, Scenes,
                                         PrefabTrack, PrefabGarage, PrefabTrackside })
            {
                if (AssetDatabase.IsValidFolder(path)) continue;
                var parent = Path.GetDirectoryName(path).Replace('\\', '/');
                AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
            }
        }

        static void ConfigureMechanicClips()
        {
            var path = $"{Models}/PLD_Mechanic.fbx";
            var importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer == null) return;
            var clips = importer.defaultClipAnimations;
            foreach (var clip in clips)
            {
                var shortName = clip.takeName.Contains("|") ? clip.takeName.Split('|').Last() : clip.takeName;
                clip.name = shortName;
                clip.loopTime = LoopingClips.Contains(shortName);
            }
            importer.clipAnimations = clips;
            importer.SaveAndReimport();
            var avatar = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Avatar>().FirstOrDefault();
            if (avatar == null || !avatar.isValid || !avatar.isHuman)
            {
                Debug.LogWarning("[PLD] Mechanic humanoid avatar invalid, falling back to Generic rig.");
                importer.animationType = ModelImporterAnimationType.Generic;
                importer.SaveAndReimport();
            }
        }

        static Material Mat(string name, string texturePath)
        {
            var path = $"{Materials}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (mat == null)
            {
                mat = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
            mat.SetTexture("_BaseMap", tex);
            mat.mainTexture = tex;
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Smoothness", 0.15f);
            mat.SetFloat("_Metallic", 0f);
            mat.SetFloat("_EnvironmentReflections", 0f);
            mat.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>Unlit material for the live steering-wheel LCD / shift lights (texture set per car at runtime).</summary>
        static Material DisplayMat()
        {
            var path = $"{Materials}/M_WheelDisplay.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "M_WheelDisplay" };
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetColor("_BaseColor", Color.white);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static T Asset<T>(string path) where T : ScriptableObject
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            if (a != null) return a;
            a = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(a, path);
            return a;
        }

        static LiveryAtlas Atlas(string assetName, string layer, string[] patterns)
        {
            var atlas = Asset<LiveryAtlas>($"{DataLivery}/{assetName}.asset");
            if (patterns == null)
            {
                atlas.patternNames = new[] { "Default" };
                atlas.baseTextures = new[] { AssetDatabase.LoadAssetAtPath<Texture2D>($"{LiveryDir}/T_{layer}Base.png") };
                atlas.maskTextures = new[] { AssetDatabase.LoadAssetAtPath<Texture2D>($"{LiveryDir}/T_{layer}Mask.png") };
            }
            else
            {
                atlas.patternNames = patterns;
                atlas.baseTextures = patterns.Select(p => AssetDatabase.LoadAssetAtPath<Texture2D>($"{LiveryDir}/T_{layer}Base_{p}.png")).ToArray();
                atlas.maskTextures = patterns.Select(p => AssetDatabase.LoadAssetAtPath<Texture2D>($"{LiveryDir}/T_{layer}Mask_{p}.png")).ToArray();
            }
            atlas.layoutJson = AssetDatabase.LoadAssetAtPath<TextAsset>($"{LiveryDir}/Livery_{layer}.json");
            atlas.stickerSheet = AssetDatabase.LoadAssetAtPath<Texture2D>($"{LiveryDir}/T_Stickers.png");
            atlas.stickerJson = AssetDatabase.LoadAssetAtPath<TextAsset>($"{LiveryDir}/Stickers.json");
            EditorUtility.SetDirty(atlas);
            return atlas;
        }

        static void Palette() => EditorUtility.SetDirty(Asset<LiveryPalette>($"{DataLivery}/LiveryPalette.asset"));

        static List<TeamLivery> Teams()
        {
            var defs = new (string key, string name, string tag, int num, Color32 p, Color32 s, Color32 a, int pattern, string[] stickers)[]
            {
                ("Red", "DREAM", "DRM", 1, new Color32(150, 34, 40, 255), new Color32(214, 210, 202, 255), new Color32(26, 26, 30, 255), 0,
                    new[] { "st_nose_R:grip", "st_nose_L:grip", "st_cover_R:octane", "st_cover_L:octane", "st_endplate_f:pld" }),
                ("Blue", "NOVA", "NVA", 7, new Color32(34, 52, 96, 255), new Color32(176, 150, 86, 255), new Color32(18, 20, 30, 255), 1,
                    new[] { "st_cover_R:volta", "st_cover_L:volta", "st_pod_R:star", "st_pod_L:star" }),
                ("Green", "VERDE", "VRD", 12, new Color32(22, 82, 66, 255), new Color32(196, 200, 186, 255), new Color32(16, 30, 26, 255), 2,
                    new[] { "st_nose_R:eco", "st_nose_L:eco", "st_cover_R:zenith", "st_cover_L:zenith" }),
                ("Yellow", "BOLT", "BLT", 5, new Color32(178, 146, 54, 255), new Color32(34, 34, 38, 255), new Color32(120, 36, 34, 255), 0,
                    new[] { "st_pod_R:bolt", "st_pod_L:bolt", "st_cover_R:turbo", "st_cover_L:turbo", "st_endplate_f:checker" }),
            };
            var list = new List<TeamLivery>();
            foreach (var d in defs)
            {
                var team = Asset<TeamLivery>($"{DataTeams}/Team_{d.key}.asset");
                team.livery = new LiveryData
                {
                    teamName = d.name, tag = d.tag, number = d.num, primary = d.p, secondary = d.s, accent = d.a, pattern = d.pattern,
                    stickers = d.stickers.Select(x => x.Split(':')).Select(x => new StickerPlacement { slotId = x[0], stickerId = x[1] }).ToList(),
                };
                EditorUtility.SetDirty(team);
                list.Add(team);
            }
            return list;
        }

        // ------------------------------------------------------------------ prefabs
        static GameObject InstantiateModel(string file)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>($"{Models}/{file}");
            if (model == null) throw new System.Exception($"[PLD] Missing model {file}");
            var go = (GameObject)PrefabUtility.InstantiatePrefab(model);
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            return go;
        }

        static void SetMaterial(Renderer r, Material m) => r.sharedMaterials = Enumerable.Repeat(m, Mathf.Max(1, r.sharedMaterials.Length)).ToArray();

        static GameObject Save(GameObject go, string folder, string name)
        {
            go.name = name;
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, $"{folder}/{name}.prefab");
            Object.DestroyImmediate(go);
            return prefab;
        }

        static GameObject BuildCar(Material body, Material tyres, LiveryAtlas atlas, TeamLivery team)
        {
            var go = InstantiateModel("PLD_Car.fbx");
            var display = DisplayMat();
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                SetMaterial(r, r.name.StartsWith("Wheel_") ? tyres : r.name.StartsWith("SteeringWheel_") ? display : body);
            var visuals = go.AddComponent<CarVisuals>();
            visuals.AutoAssign();
            var livery = go.AddComponent<LiveryApplier>();
            livery.atlas = atlas;
            livery.team = team;
            livery.templateMaterial = body;
            return Save(go, PrefabCar, "PLD_Car");
        }

        static GameObject BuildMechanic(Material mat, LiveryAtlas atlas, TeamLivery team)
        {
            var path = $"{Models}/PLD_Mechanic.fbx";
            var go = InstantiateModel("PLD_Mechanic.fbx");
            foreach (var r in go.GetComponentsInChildren<Renderer>(true)) SetMaterial(r, mat);

            var controllerPath = $"{Animations}/AC_Mechanic.controller";
            // reuse the controller asset (deleting + recreating it leaves prefabs/scenes holding a dead reference)
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath)
                             ?? AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
            var sm = controller.layers[0].stateMachine;
            foreach (var old in sm.states) sm.RemoveState(old.state);
            var clips = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview")).ToList();
            foreach (var clip in clips)
            {
                var state = sm.AddState(clip.name);
                state.motion = clip;
                if (clip.name == "Idle") sm.defaultState = state;
            }
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssetIfDirty(controller);
            var animator = go.GetComponent<Animator>() ?? go.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.avatar = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Avatar>().FirstOrDefault();

            var livery = go.AddComponent<LiveryApplier>();
            livery.atlas = atlas;
            livery.team = team;
            livery.templateMaterial = mat;
            return Save(go, PrefabCrew, "PLD_Mechanic");
        }

        static List<GameObject> BuildProps(Material mat, LiveryAtlas atlas, TeamLivery team)
        {
            var result = new List<GameObject>();
            foreach (var file in Directory.GetFiles(Models, "PLD_*.fbx").Select(Path.GetFileName))
            {
                if (file == "PLD_Car.fbx" || file == "PLD_Mechanic.fbx") continue;
                var go = InstantiateModel(file);
                foreach (var r in go.GetComponentsInChildren<Renderer>(true)) SetMaterial(r, mat);
                var livery = go.AddComponent<LiveryApplier>();
                livery.atlas = atlas;
                livery.team = team;
                livery.templateMaterial = mat;
                result.Add(Save(go, PrefabPit, Path.GetFileNameWithoutExtension(file)));
            }
            return result;
        }

        // ------------------------------------------------------------------ environment
        [MenuItem("Pit Lane Dreams/Build Environment + Kingsfield Scene", priority = 1)]
        public static void BuildEnvironmentOnly()
        {
            var teams = Teams();
            var car = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabCar}/PLD_Car.prefab");
            var mech = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabCrew}/PLD_Mechanic.prefab");
            var props = Directory.GetFiles(PrefabPit, "*.prefab").Select(p => AssetDatabase.LoadAssetAtPath<GameObject>(p)).ToList();
            BuildEnvironment(car, mech, props, teams);
            AssetDatabase.SaveAssets();
        }

        static void BuildEnvironment(GameObject car, GameObject mech, List<GameObject> pitProps, List<TeamLivery> teams)
        {
            Mat("M_Asphalt", $"{EnvTextures}/T_Asphalt.png");
            Mat("M_AsphaltPit", $"{EnvTextures}/T_AsphaltPit.png");
            Mat("M_Grass", $"{EnvTextures}/T_Grass.png");
            Mat("M_Gravel", $"{EnvTextures}/T_Gravel.png");
            Mat("M_Concrete", $"{EnvTextures}/T_Concrete.png");
            Mat("M_Kerb", $"{EnvTextures}/T_Kerb.png");
            var trackside = Mat("M_Trackside", $"{EnvTextures}/T_Trackside.png");
            trackside.SetFloat("_AlphaClip", 1f);            // catch fences are cut-out
            trackside.SetFloat("_Cutoff", 0.5f);
            trackside.EnableKeyword("_ALPHATEST_ON");
            trackside.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            trackside.SetFloat("_Cull", 0f);                 // fences / thin barriers visible from both sides
            var garageMat = Mat("M_Garage", $"{LiveryDir}/T_GarageBase.png");
            var laGarage = Atlas("LA_Garage", "Garage", null);

            var envPrefabs = new Dictionary<string, GameObject>();
            foreach (var file in Directory.GetFiles(EnvModels, "*.fbx"))
            {
                var path = file.Replace('\\', '/');
                var importer = (ModelImporter)AssetImporter.GetAtPath(path);
                importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
                importer.SearchAndRemapMaterials(ModelImporterMaterialName.BasedOnMaterialName, ModelImporterMaterialSearch.Everywhere);
                importer.SaveAndReimport();

                var name = Path.GetFileNameWithoutExtension(path);
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var go = (GameObject)PrefabUtility.InstantiatePrefab(model);
                PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                string folder = name.StartsWith("Track_") ? PrefabTrack
                    : name is "PLD_Garage" or "PLD_PitWallStand" ? PrefabGarage : PrefabTrackside;
                if (folder == PrefabGarage)
                {
                    var livery = go.AddComponent<LiveryApplier>();
                    livery.atlas = laGarage;
                    livery.team = teams[0];
                    livery.templateMaterial = garageMat;
                }
                if (name.StartsWith("Track_"))
                {
                    foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
                    {
                        if (r.name == "Ground") { if (!r.GetComponent<BoxCollider>()) r.gameObject.AddComponent<BoxCollider>(); }
                        else if (!r.GetComponent<MeshCollider>()) r.gameObject.AddComponent<MeshCollider>();
                        r.gameObject.isStatic = true;
                    }
                }
                envPrefabs[name] = Save(go, folder, name);
            }
            BuildCircuitScene(envPrefabs, car, mech, pitProps, teams);
        }

        static void BuildCircuitScene(Dictionary<string, GameObject> env, GameObject car, GameObject mech,
                                      List<GameObject> pitProps, List<TeamLivery> teams)
        {
            if (!env.TryGetValue("Track_Kingsfield", out var trackPrefab)) return;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var track = (GameObject)PrefabUtility.InstantiatePrefab(trackPrefab);
            var dressing = new GameObject("Dressing").transform;
            var teamsRoot = new GameObject("Teams").transform;
            int garageIndex = 0;
            Transform firstBox = null;
            foreach (var t in track.GetComponentsInChildren<Transform>().ToList())
            {
                if (t.name.StartsWith("Spawn_"))
                {
                    var prefabName = t.name.Substring(6, t.name.LastIndexOf('_') - 6);
                    if (env.TryGetValue(prefabName, out var prefab))
                    {
                        var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, dressing);
                        inst.transform.SetPositionAndRotation(t.position, t.rotation);
                        var la = inst.GetComponent<LiveryApplier>();
                        if (la) la.team = teams[garageIndex % teams.Count];
                    }
                }
                else if (t.name.StartsWith("Socket_Garage_") && env.TryGetValue("PLD_Garage", out var garage))
                {
                    var inst = (GameObject)PrefabUtility.InstantiatePrefab(garage, teamsRoot);
                    inst.transform.SetPositionAndRotation(t.position, t.rotation);
                    inst.GetComponent<LiveryApplier>().team = teams[garageIndex % teams.Count];
                    garageIndex++;
                }
                else if (t.name == "Socket_PitBox_10") firstBox = t;
            }
            // grid: 8 cars in team liveries
            for (int g = 0; g < 8; g++)
            {
                var slot = track.GetComponentsInChildren<Transform>().FirstOrDefault(x => x.name == $"Socket_Grid_{g:00}");
                if (!slot || !car) continue;
                var c = (GameObject)PrefabUtility.InstantiatePrefab(car, teamsRoot);
                c.transform.SetPositionAndRotation(slot.position - slot.forward * PitLaneDreams.Race.RaceBootstrap.GridSetback, slot.rotation);
                c.GetComponent<LiveryApplier>().team = teams[g % teams.Count];
            }
            // a pit stop in progress in box 10
            if (firstBox && car && mech)
            {
                var c = (GameObject)PrefabUtility.InstantiatePrefab(car, teamsRoot);
                c.transform.SetPositionAndRotation(firstBox.position, firstBox.rotation);
                var visuals = c.GetComponent<CarVisuals>();
                foreach (var socket in new[] { "Crew_FL", "Crew_FR", "Crew_RL", "Crew_RR", "Crew_FrontJack", "Crew_RearJack" })
                {
                    var s = visuals.GetSocket(socket);
                    if (!s) continue;
                    var m = (GameObject)PrefabUtility.InstantiatePrefab(mech, teamsRoot);
                    var toCar = c.transform.position - s.position;
                    toCar.y = 0;
                    m.transform.SetPositionAndRotation(s.position, toCar.sqrMagnitude > 0.01f ? Quaternion.LookRotation(toCar) : s.rotation);
                }
            }
            var cam = Camera.main;
            var start = track.GetComponentsInChildren<Transform>().FirstOrDefault(x => x.name == "Socket_StartFinish");
            if (cam && start)
            {
                cam.transform.position = start.position - start.forward * 70f + start.right * 6f + Vector3.up * 6f;
                cam.transform.LookAt(start.position + start.forward * 20f);
                cam.farClipPlane = 3000f;
                cam.fieldOfView = 50f;
            }
            var light = Object.FindFirstObjectByType<Light>();
            if (light) light.transform.rotation = Quaternion.Euler(48, -30, 0);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 400f;
            RenderSettings.fogEndDistance = 1800f;
            RenderSettings.fogColor = new Color(0.62f, 0.66f, 0.72f);
            // race session: player car on grid slot 0, HUD, pause menu
            var boot = new GameObject("RaceBootstrap").AddComponent<PitLaneDreams.Race.RaceBootstrap>();
            boot.carPrefab = car;
            boot.trackJson = AssetDatabase.LoadAssetAtPath<TextAsset>($"{Root}/Data/Tracks/Kingsfield.json");
            boot.playerTeam = teams[0];
            boot.teams = teams.ToArray();
            boot.mechanicPrefab = mech;
            boot.gridSlot = 3;
            EditorSceneManager.SaveScene(scene, $"{Scenes}/Kingsfield.unity");
            BuildMainMenu(car, mech, teams);
        }

        /// <summary>Main menu backdrop: our team garage at dusk, the car on stands-ready, the crew in pit-stop poses.</summary>
        static void BuildMainMenu(GameObject car, GameObject mech, List<TeamLivery> teams)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var team = teams[0];
            GameObject Place(string path, Vector3 pos, float yaw, Transform parent = null)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (!prefab) return null;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
                go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0));
                var la = go.GetComponent<LiveryApplier>();
                if (la) la.team = team;
                return go;
            }
            var set = new GameObject("GarageSet").transform;
            Place($"{PrefabGarage}/PLD_Garage.prefab", Vector3.zero, 0f, set);
            // the pit lane outside the door
            var lane = GameObject.CreatePrimitive(PrimitiveType.Plane);
            lane.name = "PitLane";
            lane.transform.SetParent(set);
            lane.transform.position = new Vector3(0, -0.01f, 12f);
            lane.transform.localScale = new Vector3(8, 1, 2.4f);
            var asphalt = AssetDatabase.LoadAssetAtPath<Material>($"{Materials}/M_AsphaltPit.mat") ?? AssetDatabase.LoadAssetAtPath<Material>($"{Materials}/M_ShowcaseGround.mat");
            lane.GetComponent<Renderer>().sharedMaterial = asphalt;

            Transform focus = null;
            CarVisuals vis = null;
            if (car)
            {
                var c = (GameObject)PrefabUtility.InstantiatePrefab(car);
                c.transform.SetPositionAndRotation(new Vector3(0f, 0f, -5.5f), Quaternion.identity);
                c.GetComponent<LiveryApplier>().team = team;
                vis = c.GetComponent<CarVisuals>();
                focus = new GameObject("MenuFocus").transform;
                focus.position = c.transform.position + Vector3.up * 0.4f;
            }
            // props: blanketed sets, stacks, cart, jack, gun, air bottle, release light
            float[] zs = { -3.2f, -4.4f, -5.6f };
            string[] comps = { "Soft", "Medium", "Hard" };
            for (int i = 0; i < 3; i++)
            {
                Place($"{PrefabPit}/PLD_Tyre_Blanketed_{comps[i]}.prefab", new Vector3(-4.6f, 0f, zs[i]), 90f, set);
                Place($"{PrefabPit}/PLD_TyreStack_{comps[i]}.prefab", new Vector3(-5.1f, 0f, -9f - i * 1.2f), 0f, set);
            }
            Place($"{PrefabPit}/PLD_ToolCart.prefab", new Vector3(3.9f, 0f, -4.2f), -90f, set);
            Place($"{PrefabPit}/PLD_AirBottle.prefab", new Vector3(4.6f, 0f, -8.6f), 0f, set);
            Place($"{PrefabPit}/PLD_FrontJack.prefab", new Vector3(0f, 0f, -1.6f), 180f, set);
            Place($"{PrefabPit}/PLD_WheelGun.prefab", new Vector3(2.0f, 0f, -3.2f), 30f, set);
            Place($"{PrefabPit}/PLD_PitLightGantry.prefab", new Vector3(0f, 0f, 1.2f), 0f, set);

            // crew in pit-stop poses around the car
            var crew = new List<Animator>();
            var states = new List<string>();
            void Crew(string socket, string state, Vector3 fallback)
            {
                if (!mech) return;
                var sock = vis ? vis.GetSocket(socket) : null;
                var pos = sock ? sock.position : fallback;
                var m = (GameObject)PrefabUtility.InstantiatePrefab(mech, set);
                var toCar = (focus ? focus.position : Vector3.zero) - pos;
                toCar.y = 0;
                m.transform.SetPositionAndRotation(new Vector3(pos.x, 0f, pos.z), toCar.sqrMagnitude > 0.01f ? Quaternion.LookRotation(toCar) : Quaternion.identity);
                m.GetComponent<LiveryApplier>().team = team;
                crew.Add(m.GetComponent<Animator>());
                states.Add(state);
            }
            Crew("Crew_FL", "WheelGun_Kneel", new Vector3(-1.5f, 0, -3.75f));
            Crew("Crew_RR", "WheelGun_Kneel", new Vector3(1.5f, 0, -7.15f));

            Crew("Crew_RL", "Tyre_Carry", new Vector3(-2.2f, 0, -7.4f));
            Crew("", "Idle", new Vector3(3.3f, 0, -3.0f));
            Crew("", "Celebrate", new Vector3(-3.0f, 0, -10.5f));

            // dusk outside, warm work lights inside, a red rim light behind the car
            var sun = Object.FindFirstObjectByType<Light>();
            if (sun)
            {
                sun.transform.rotation = Quaternion.Euler(14, -160, 0);
                sun.color = new Color(1f, 0.62f, 0.38f);
                sun.intensity = 0.9f;
            }
            var lights = new List<Light>();
            Light Point(string n, Vector3 p, Color c, float intensity, float range)
            {
                var l = new GameObject(n).AddComponent<Light>();
                l.type = LightType.Point;
                l.transform.position = p;
                l.color = c;
                l.intensity = intensity;
                l.range = range;
                l.shadows = LightShadows.None;
                lights.Add(l);
                return l;
            }
            Point("WorkLight_A", new Vector3(0, 4.8f, -3f), new Color(1f, 0.9f, 0.75f), 6f, 11f);
            Point("WorkLight_B", new Vector3(0, 4.8f, -8f), new Color(1f, 0.9f, 0.75f), 6f, 11f);
            Point("WorkLight_C", new Vector3(0, 4.8f, -13f), new Color(1f, 0.9f, 0.75f), 4f, 10f);
            Point("RimRed", new Vector3(0, 1.2f, -9.5f), new Color(1f, 0.2f, 0.15f), 4f, 7f);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.20f, 0.22f, 0.30f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 25f;
            RenderSettings.fogEndDistance = 120f;
            RenderSettings.fogColor = new Color(0.32f, 0.26f, 0.30f);

            var cam = Camera.main;
            cam.fieldOfView = 42;
            cam.farClipPlane = 500f;
            cam.transform.position = new Vector3(2.6f, 1.45f, 0.2f);
            if (focus) cam.transform.LookAt(focus);
            var menuScene = new GameObject("MenuScene").AddComponent<PitLaneDreams.UI.MenuScene>();
            menuScene.focus = focus;
            menuScene.crew = crew.ToArray();
            menuScene.crewStates = states.ToArray();
            menuScene.flicker = lights.ToArray();
            menuScene.baseYaw = 25f;
            if (focus) menuScene.ApplyPose(cam, 0f);
            new GameObject("GameMenu").AddComponent<PitLaneDreams.UI.GameMenu>().mode = PitLaneDreams.UI.GameMenu.Mode.Main;
            EditorSceneManager.SaveScene(scene, $"{Scenes}/MainMenu.unity");
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene($"{Scenes}/MainMenu.unity", true),
                new EditorBuildSettingsScene($"{Scenes}/Kingsfield.unity", true),
                new EditorBuildSettingsScene($"{Scenes}/ArtShowcase.unity", true),
            };
        }

        // ------------------------------------------------------------------ showcase scene
        static void BuildShowcase(GameObject car, GameObject mech, List<GameObject> props, List<TeamLivery> teams)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.localScale = new Vector3(4, 1, 4);
            var groundPath = $"{Materials}/M_ShowcaseGround.mat";
            var groundMat = AssetDatabase.LoadAssetAtPath<Material>(groundPath);
            if (groundMat == null)
            {
                groundMat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(0.19f, 0.2f, 0.22f) };
                AssetDatabase.CreateAsset(groundMat, groundPath);
            }
            ground.GetComponent<Renderer>().sharedMaterial = groundMat;

            for (int i = 0; i < teams.Count; i++)
            {
                var c = (GameObject)PrefabUtility.InstantiatePrefab(car);
                c.transform.position = new Vector3(-4.5f + i * 3f, 0, 0);
                c.GetComponent<LiveryApplier>().team = teams[i];
                var m = (GameObject)PrefabUtility.InstantiatePrefab(mech);
                m.transform.position = new Vector3(-4.5f + i * 3f + 1.4f, 0, -2.2f);
                m.transform.rotation = Quaternion.Euler(0, 180, 0);
                m.GetComponent<LiveryApplier>().team = teams[i];
            }
            for (int i = 0; i < props.Count; i++)
            {
                var p = (GameObject)PrefabUtility.InstantiatePrefab(props[i]);
                p.transform.position = new Vector3(-6f + i * 1.1f, p.name.Contains("Gantry") ? 2.5f : 0f, 5f);
            }
            var cam = Camera.main;
            if (cam)
            {
                cam.transform.position = new Vector3(6.5f, 4.5f, -9f);
                cam.transform.LookAt(new Vector3(0, 0.4f, 0.5f));
                cam.fieldOfView = 45;
            }
            var light = Object.FindFirstObjectByType<Light>();
            if (light) light.transform.rotation = Quaternion.Euler(50, -35, 0);
            EditorSceneManager.SaveScene(scene, $"{Scenes}/ArtShowcase.unity");
        }
    }
}
