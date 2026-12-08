using System.Collections.Generic;
using System.IO;
using HoleOut.Runtime;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace HoleSortJam.CharacterCandidates.Editor
{
    /// <summary>
    /// Dựng các prefab nhân vật demo từ bộ mesh ứng viên và đổi nhanh trên HoleOutVisuals
    /// mà không sửa prefab gốc HoleOutAgent.prefab.
    /// </summary>
    public static class CharacterDemoSwitcher
    {
        const string RootFolder = "Assets/04art/Development/CharacterCandidates";
        const string MeshFolder = RootFolder + "/Mesh";
        const string DemoFolder = RootFolder + "/Demo";
        const string DemoMeshFolder = DemoFolder + "/Meshes";
        const string DemoPrefabFolder = DemoFolder + "/Prefabs";
        const string DemoAnimFolder = DemoFolder + "/Animations";

        const string OriginalAgentPath = "Assets/03prefab/Gameplay/HoleOutAgent.prefab";
        const string VisualsPath = "Assets/07data/HoleOutVisuals.asset";
        const string DefaultBodyMatPath = "Assets/04art/Gameplay/Materials/HoleOut_L_Picture.mat";
        const string EyeMatPath = "Assets/04art/Shared/Materials/eye.mat";

        const string CubePrefabPath = DemoPrefabFolder + "/DemoAgent_Cube.prefab";
        const string AmbulancePrefabPath = DemoPrefabFolder + "/DemoAgent_CharAmbulance.prefab";
        const string FireManPrefabPath = DemoPrefabFolder + "/DemoAgent_FireMan.prefab";
        const string CrewControllerPath = DemoAnimFolder + "/DemoCrewAgent.controller";
        const string CubeControllerPath = DemoAnimFolder + "/DemoCubeAgent.controller";
        const string DemoCubeMeshPath = DemoMeshFolder + "/Demo_Cube.asset";

        // Chiều cao chuẩn cho các mesh rig sẵn (Char_Ambulance_2, fire_man).
        const float TargetCharacterHeight = 1.10f;

        // Bề ngang đầu Cube (đơn vị prefab trước tỉ lệ gốc) giữ bằng bản trước khi kéo dài chân.
        const float TargetHeadWidth = 0.755f;

        // Chân gốc cao 0.24 bị khối đầu che gần hết; kéo dài để nhìn rõ bước chạy.
        const float LegTop = 0.24f;
        const float LegStretch = 1.35f;
        const float LegLift = LegTop * (LegStretch - 1f);

        // Thân hơi tối hơn ô tranh cùng màu để nhân vật tách khỏi hàng tranh phía sau.
        const float CubeBodyShade = 0.9f;

        // Vị trí khớp (theo không gian mesh Demo_Cube đã căn giữa, chân tại Y=0).
        static readonly Vector3 HipsPos = new Vector3(0f, LegTop * LegStretch, 0.12f);
        static readonly Vector3 HeadLocalPos = new Vector3(0f, 0.30f, -0.02f);
        static readonly Vector3 ArmLLocalPos = new Vector3(-0.14f, 0.21f, 0f);
        static readonly Vector3 ArmRLocalPos = new Vector3(0.14f, 0.21f, 0f);
        static readonly Vector3 LegLLocalPos = new Vector3(-0.11f, -0.03f, 0f);
        static readonly Vector3 LegRLocalPos = new Vector3(0.11f, -0.03f, 0f);

        [MenuItem("Tools/Character Candidates/Demo/1. Build All and Switch to Cube")]
        public static void BuildAllAndSwitchToCube()
        {
            BuildAllDemoPrefabs();
            SwitchVisualsAgent(CubePrefabPath, "Cube (Rigged Anim)");
        }

        [MenuItem("Tools/Character Candidates/Demo/2. Switch to Char_Ambulance_2 (Rigged)")]
        public static void SwitchToAmbulance()
        {
            if (AssetDatabase.LoadAssetAtPath<AgentRig>(AmbulancePrefabPath) == null)
                BuildAllDemoPrefabs();
            SwitchVisualsAgent(AmbulancePrefabPath, "Char_Ambulance_2 (Rigged)");
        }

        [MenuItem("Tools/Character Candidates/Demo/3. Switch to fire_man (Rigged)")]
        public static void SwitchToFireMan()
        {
            if (AssetDatabase.LoadAssetAtPath<AgentRig>(FireManPrefabPath) == null)
                BuildAllDemoPrefabs();
            SwitchVisualsAgent(FireManPrefabPath, "fire_man (Rigged)");
        }

        [MenuItem("Tools/Character Candidates/Demo/4. Restore Original HoleOutAgent")]
        public static void RestoreOriginal()
        {
            SwitchVisualsAgent(OriginalAgentPath, "Original HoleOutAgent");
        }

        public static void BuildAllDemoPrefabs()
        {
            EnsureFolder(DemoFolder);
            EnsureFolder(DemoMeshFolder);
            EnsureFolder(DemoPrefabFolder);
            EnsureFolder(DemoAnimFolder);

            var defaultMat = AssetDatabase.LoadAssetAtPath<Material>(DefaultBodyMatPath);
            var crewController = BuildCrewAnimatorController();
            var cubeController = BuildCubeAnimatorController();

            var eyeMat = AssetDatabase.LoadAssetAtPath<Material>(EyeMatPath);
            BuildCubeDemoPrefab(cubeController, defaultMat, eyeMat);
            BuildRiggedDemoPrefab(
                MeshFolder + "/Char_Ambulance_2.asset",
                AmbulancePrefabPath,
                "DemoAgent_CharAmbulance",
                crewController,
                defaultMat);
            BuildRiggedDemoPrefab(
                MeshFolder + "/fire_man.asset",
                FireManPrefabPath,
                "DemoAgent_FireMan",
                crewController,
                defaultMat);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[CharacterDemo] Đã dựng xong 3 prefab demo: Cube (có mắt + anim), Char_Ambulance_2, fire_man.");
        }

        static void BuildCubeDemoPrefab(RuntimeAnimatorController controller, Material defaultMat, Material eyeMat)
        {
            var sourceMesh = AssetDatabase.LoadAssetAtPath<Mesh>(MeshFolder + "/Cube.asset");
            if (sourceMesh == null)
            {
                Debug.LogError("[CharacterDemo] Không tìm thấy mesh Cube.asset.");
                return;
            }

            var root = CreateCleanAgentShell("DemoAgent_Cube", out var rig);
            try
            {
                var modelRoot = new GameObject("DemoModel");
                modelRoot.transform.SetParent(root.transform, false);

                // Gốc cho shader HoleOut/Picture Cell (trục Z dựng đứng tại chân nhân vật).
                var shaderRoot = new GameObject("ShaderRoot");
                shaderRoot.transform.SetParent(modelRoot.transform, false);
                shaderRoot.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);

                // Khung 6 xương nhẹ cho Cube: Hips -> Head, Arm_L, Arm_R, Leg_L, Leg_R.
                var armature = MakeBone("Armature", modelRoot.transform, Vector3.zero, Quaternion.identity, Vector3.one);
                var hips = MakeBone("Hips", armature, HipsPos, Quaternion.identity, Vector3.one);
                var head = MakeBone("Head", hips, HeadLocalPos, Quaternion.identity, Vector3.one);
                var armL = MakeBone("Arm_L", hips, ArmLLocalPos, Quaternion.identity, Vector3.one);
                var armR = MakeBone("Arm_R", hips, ArmRLocalPos, Quaternion.identity, Vector3.one);
                var legL = MakeBone("Leg_L", hips, LegLLocalPos, Quaternion.identity, Vector3.one);
                var legR = MakeBone("Leg_R", hips, LegRLocalPos, Quaternion.identity, Vector3.one);
                var bones = new[] { hips, head, armL, armR, legL, legR };

                var meshGo = new GameObject("CubeBody");
                meshGo.transform.SetParent(modelRoot.transform, false);

                var cubeMesh = CreateRiggedCubeMesh(sourceMesh, bones, meshGo.transform, DemoCubeMeshPath, "Demo_Cube");
                float uniformScale = TargetHeadWidth / Mathf.Max(0.01f, cubeMesh.bounds.size.x);
                modelRoot.transform.localScale = Vector3.one * uniformScale;

                var smr = meshGo.AddComponent<SkinnedMeshRenderer>();
                smr.sharedMesh = cubeMesh;
                smr.bones = bones;
                smr.rootBone = shaderRoot.transform;
                smr.sharedMaterials = new[] { defaultMat, eyeMat ? eyeMat : defaultMat };
                smr.updateWhenOffscreen = false;
                smr.localBounds = TransformBoundsToRoot(cubeMesh.bounds, shaderRoot.transform, modelRoot.transform);

                var animator = modelRoot.AddComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

                rig.body = smr;
                rig.animator = animator;
                rig.bodyHalfSize = Mathf.Max(cubeMesh.bounds.extents.x, cubeMesh.bounds.extents.z) * uniformScale;
                rig.bodyHeight = cubeMesh.bounds.size.y * uniformScale;
                rig.bodyShade = CubeBodyShade;

                PrefabUtility.SaveAsPrefabAsset(root, CubePrefabPath);
                Debug.Log($"[CharacterDemo] Cube demo (anim): scale={uniformScale:F3}, submeshes={cubeMesh.subMeshCount}, halfSize={rig.bodyHalfSize:F3}, height={rig.bodyHeight:F3}");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        /// <summary>
        /// Dựng mesh Cube có xương: 2 chấm mắt gốc (đỉnh 3..18) ở submesh 1, kéo dài chân và gán weight mượt cho 6 xương Hips/Head/Arm_L/Arm_R/Leg_L/Leg_R.
        /// </summary>
        static Mesh CreateRiggedCubeMesh(Mesh source, Transform[] bones, Transform meshTransform, string assetPath, string meshName)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            var mesh = existing != null ? existing : new Mesh();
            mesh.Clear();
            mesh.name = meshName;

            var srcVerts = source.vertices;
            var b = source.bounds;
            var offset = new Vector3(-b.center.x, -b.min.y, -b.center.z);
            int srcCount = srcVerts.Length;

            var verts = new List<Vector3>(srcCount);
            for (int i = 0; i < srcCount; i++)
            {
                var p = srcVerts[i] + offset;
                // Đẩy nhẹ 2 chấm mắt ra trước 4mm để không bị z-fighting với mặt đầu.
                if (IsEyeVertex(i)) p.z += 0.004f;
                bool bodyOrLegs = i >= 151 && i <= 215;
                p.y = bodyOrLegs && p.y < LegTop ? p.y * LegStretch : p.y + LegLift;
                verts.Add(p);
            }

            var normals = new List<Vector3>(source.normals);
            var uvs = new List<Vector2>(source.uv);
            var tangents = new List<Vector4>(source.tangents);
            bool hasTangents = tangents.Count == srcCount;

            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            if (hasTangents) mesh.SetTangents(tangents);
            mesh.SetUVs(0, uvs);

            // Tách tam giác 2 chấm mắt nhỏ gốc sang submesh 1 (material mắt đen); thân ở submesh 0.
            var srcTris = source.GetTriangles(0);
            var bodyTris = new List<int>(srcTris.Length);
            var eyeTris = new List<int>(36);
            for (int i = 0; i < srcTris.Length; i += 3)
            {
                int a = srcTris[i], c0 = srcTris[i + 1], c1 = srcTris[i + 2];
                var target = IsEyeVertex(a) && IsEyeVertex(c0) && IsEyeVertex(c1) ? eyeTris : bodyTris;
                target.Add(a);
                target.Add(c0);
                target.Add(c1);
            }

            mesh.subMeshCount = 2;
            mesh.SetTriangles(bodyTris, 0);
            mesh.SetTriangles(eyeTris, 1);

            // Gán trọng số xương theo đúng 6 khối liên thông của Cube.asset:
            // 0..150 = đầu + 2 mắt -> Head (1)
            // 151..215 = thân + 2 chân -> Hips (0) pha mượt sang Leg_L (4) / Leg_R (5)
            // 216..258 = tay phải -> Arm_R (3) pha nhẹ ở gốc vai
            // 259..301 = tay trái -> Arm_L (2) pha nhẹ ở gốc vai
            // Ngưỡng tính theo vị trí gốc (trước khi kéo dài chân).
            var weights = new BoneWeight[verts.Count];
            for (int i = 0; i < verts.Count; i++)
            {
                var p = srcVerts[i] + offset;
                if (i <= 150)
                {
                    weights[i] = SingleWeight(1); // Head
                }
                else if (i <= 215)
                {
                    if (p.y < LegTop)
                    {
                        // Giữa háng pha đều sang Hips để 2 chân đạp ngược pha không xé rách mesh.
                        float down = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(LegTop, 0.10f, p.y));
                        float side = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.01f, 0.07f, Mathf.Abs(p.x)));
                        float legW = down * side;
                        int legBone = p.x < 0f ? 4 : 5;
                        weights[i] = BlendWeight(legBone, legW, 0, 1f - legW);
                    }
                    else
                    {
                        weights[i] = SingleWeight(0); // Hips
                    }
                }
                else if (i <= 258)
                {
                    float armW = Mathf.SmoothStep(0.35f, 1f, Mathf.InverseLerp(0.06f, 0.17f, p.x));
                    weights[i] = BlendWeight(3, armW, 0, 1f - armW); // Arm_R + Hips
                }
                else
                {
                    float armW = Mathf.SmoothStep(0.35f, 1f, Mathf.InverseLerp(0.06f, 0.17f, -p.x));
                    weights[i] = BlendWeight(2, armW, 0, 1f - armW); // Arm_L + Hips
                }
            }
            mesh.boneWeights = weights;

            var bindposes = new Matrix4x4[bones.Length];
            for (int i = 0; i < bones.Length; i++)
                bindposes[i] = bones[i].worldToLocalMatrix * meshTransform.localToWorldMatrix;
            mesh.bindposes = bindposes;
            mesh.RecalculateBounds();

            if (existing == null)
                AssetDatabase.CreateAsset(mesh, assetPath);
            else
                EditorUtility.SetDirty(mesh);
            return mesh;
        }

        static bool IsEyeVertex(int index) => index >= 3 && index <= 18;


        static BoneWeight SingleWeight(int bone) => new BoneWeight { boneIndex0 = bone, weight0 = 1f };

        static BoneWeight BlendWeight(int b0, float w0, int b1, float w1)
        {
            if (w1 <= 0.001f) return SingleWeight(b0);
            if (w0 <= 0.001f) return SingleWeight(b1);
            float sum = w0 + w1;
            return new BoneWeight { boneIndex0 = b0, weight0 = w0 / sum, boneIndex1 = b1, weight1 = w1 / sum };
        }

        static RuntimeAnimatorController BuildCubeAnimatorController()
        {
            var idleClip = SaveClip(BuildCubeIdleClip(), DemoAnimFolder + "/Cube_Idle.anim");
            var runClip = SaveClip(BuildCubeRunClip(), DemoAnimFolder + "/Cube_Run.anim");
            var jumpClip = SaveClip(BuildCubeJumpClip(), DemoAnimFolder + "/Cube_Jump.anim");

            if (AssetDatabase.LoadAssetAtPath<AnimatorController>(CubeControllerPath) != null)
                AssetDatabase.DeleteAsset(CubeControllerPath);

            var controller = AnimatorController.CreateAnimatorControllerAtPath(CubeControllerPath);
            controller.AddParameter("Run", AnimatorControllerParameterType.Bool);
            controller.AddParameter("Run Start", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Jump", AnimatorControllerParameterType.Trigger);

            var sm = controller.layers[0].stateMachine;
            var idleState = sm.AddState("Idle");
            idleState.motion = idleClip;
            sm.defaultState = idleState;

            var runState = sm.AddState("Run");
            runState.motion = runClip;
            runState.speed = 1.45f;

            var jumpState = sm.AddState("Jump");
            jumpState.motion = jumpClip;
            jumpState.speed = 1f;

            var toRun = sm.AddAnyStateTransition(runState);
            toRun.AddCondition(AnimatorConditionMode.If, 0f, "Run Start");
            toRun.hasExitTime = false;
            toRun.duration = 0.04f;
            toRun.canTransitionToSelf = true;

            var runToIdle = runState.AddTransition(idleState);
            runToIdle.AddCondition(AnimatorConditionMode.IfNot, 0f, "Run");
            runToIdle.hasExitTime = false;
            runToIdle.duration = 0.06f;

            var toJump = sm.AddAnyStateTransition(jumpState);
            toJump.AddCondition(AnimatorConditionMode.If, 0f, "Jump");
            toJump.hasExitTime = false;
            toJump.duration = 0.03f;
            toJump.canTransitionToSelf = false;

            EditorUtility.SetDirty(controller);
            return controller;
        }

        const string HipsPath = "Armature/Hips";
        const string HeadPath = "Armature/Hips/Head";
        const string ArmLPath = "Armature/Hips/Arm_L";
        const string ArmRPath = "Armature/Hips/Arm_R";
        const string LegLPath = "Armature/Hips/Leg_L";
        const string LegRPath = "Armature/Hips/Leg_R";

        static AnimationClip BuildCubeIdleClip()
        {
            var clip = new AnimationClip { name = "Cube_Idle", frameRate = 60f };
            float d = 1.2f;

            SetPosCurve(clip, HipsPath, new[]
            {
                (0f, HipsPos),
                (d * 0.5f, HipsPos + Vector3.up * 0.015f),
                (d, HipsPos),
            });
            SetEulerCurve(clip, HipsPath, new[]
            {
                (0f, Vector3.zero),
                (d * 0.5f, new Vector3(0f, 0f, 1.5f)),
                (d, Vector3.zero),
            });
            SetEulerCurve(clip, HeadPath, new[]
            {
                (0f, new Vector3(0f, 0f, -2f)),
                (d * 0.5f, new Vector3(3f, 0f, 2f)),
                (d, new Vector3(0f, 0f, -2f)),
            });
            SetEulerCurve(clip, ArmLPath, new[]
            {
                (0f, new Vector3(4f, 0f, 4f)),
                (d * 0.5f, new Vector3(-4f, 0f, 9f)),
                (d, new Vector3(4f, 0f, 4f)),
            });
            SetEulerCurve(clip, ArmRPath, new[]
            {
                (0f, new Vector3(-4f, 0f, -4f)),
                (d * 0.5f, new Vector3(4f, 0f, -9f)),
                (d, new Vector3(-4f, 0f, -4f)),
            });
            SetEulerCurve(clip, LegLPath, new[] { (0f, Vector3.zero), (d, Vector3.zero) });
            SetEulerCurve(clip, LegRPath, new[] { (0f, Vector3.zero), (d, Vector3.zero) });

            SetLoop(clip, true);
            return clip;
        }

        static AnimationClip BuildCubeRunClip()
        {
            var clip = new AnimationClip { name = "Cube_Run", frameRate = 60f };
            float d = 0.40f;
            float q1 = d * 0.25f, q2 = d * 0.50f, q3 = d * 0.75f;

            // Hips: nhịp nảy 2 lần mỗi chu kỳ + chúi nhẹ về trước + xoay hông.
            SetPosCurve(clip, HipsPath, new[]
            {
                (0f, HipsPos + Vector3.up * 0.035f),
                (q1, HipsPos - Vector3.up * 0.015f),
                (q2, HipsPos + Vector3.up * 0.035f),
                (q3, HipsPos - Vector3.up * 0.015f),
                (d, HipsPos + Vector3.up * 0.035f),
            });
            SetEulerCurve(clip, HipsPath, new[]
            {
                (0f, new Vector3(11f, 9f, 5f)),
                (q1, new Vector3(7f, 0f, 0f)),
                (q2, new Vector3(11f, -9f, -5f)),
                (q3, new Vector3(7f, 0f, 0f)),
                (d, new Vector3(11f, 9f, 5f)),
            });
            // Đầu giữ thẳng hướng phía trước và lắc nhẹ theo bước chạy.
            SetEulerCurve(clip, HeadPath, new[]
            {
                (0f, new Vector3(-7f, -5f, -4f)),
                (q1, new Vector3(-3f, 0f, 0f)),
                (q2, new Vector3(-7f, 5f, 4f)),
                (q3, new Vector3(-3f, 0f, 0f)),
                (d, new Vector3(-7f, -5f, -4f)),
            });
            // Chân đạp ngược pha; biên độ ~40° để mesh chân ngắn không gãy ở háng.
            SetEulerCurve(clip, LegLPath, new[]
            {
                (0f, new Vector3(-40f, 0f, 0f)),
                (q1, new Vector3(4f, 0f, 0f)),
                (q2, new Vector3(38f, 0f, 0f)),
                (q3, new Vector3(-12f, 0f, 0f)),
                (d, new Vector3(-40f, 0f, 0f)),
            });
            SetEulerCurve(clip, LegRPath, new[]
            {
                (0f, new Vector3(38f, 0f, 0f)),
                (q1, new Vector3(-12f, 0f, 0f)),
                (q2, new Vector3(-40f, 0f, 0f)),
                (q3, new Vector3(4f, 0f, 0f)),
                (d, new Vector3(38f, 0f, 0f)),
            });
            // Tay vung ngược pha với chân cùng bên, hơi dang ra cho dáng chibi sinh động.
            SetEulerCurve(clip, ArmLPath, new[]
            {
                (0f, new Vector3(48f, 0f, 12f)),
                (q1, new Vector3(0f, 0f, 8f)),
                (q2, new Vector3(-52f, 0f, 14f)),
                (q3, new Vector3(0f, 0f, 8f)),
                (d, new Vector3(48f, 0f, 12f)),
            });
            SetEulerCurve(clip, ArmRPath, new[]
            {
                (0f, new Vector3(-52f, 0f, -14f)),
                (q1, new Vector3(0f, 0f, -8f)),
                (q2, new Vector3(48f, 0f, -12f)),
                (q3, new Vector3(0f, 0f, -8f)),
                (d, new Vector3(-52f, 0f, -14f)),
            });

            SetLoop(clip, true);
            return clip;
        }

        static AnimationClip BuildCubeJumpClip()
        {
            var clip = new AnimationClip { name = "Cube_Jump", frameRate = 60f };
            // Mốc rời đất trùng đúng AgentRig.JumpTakeoffTime = 1/3 giây.
            float tCrouch = 0.22f;
            float tTakeoff = AgentRig.JumpTakeoffTime;
            float tApex = 0.56f;
            float tEnd = 0.90f;

            SetPosCurve(clip, HipsPath, new[]
            {
                (0f, HipsPos),
                (tCrouch, HipsPos + Vector3.down * 0.08f),
                (tTakeoff, HipsPos + Vector3.up * 0.05f),
                (tApex, HipsPos + Vector3.up * 0.03f),
                (tEnd, HipsPos),
            });
            SetEulerCurve(clip, HipsPath, new[]
            {
                (0f, Vector3.zero),
                (tCrouch, new Vector3(18f, 0f, 0f)),
                (tTakeoff, new Vector3(-10f, 0f, 0f)),
                (tApex, new Vector3(8f, 0f, 0f)),
                (tEnd, new Vector3(14f, 0f, 0f)),
            });
            SetEulerCurve(clip, HeadPath, new[]
            {
                (0f, Vector3.zero),
                (tCrouch, new Vector3(-14f, 0f, 0f)),
                (tTakeoff, new Vector3(-6f, 0f, 0f)),
                (tApex, new Vector3(6f, 0f, 0f)),
                (tEnd, new Vector3(10f, 0f, 0f)),
            });
            // Tay vung ra sau lấy đà rồi dang chéo lên khi bật nhảy (thoát hẳn khỏi khối đầu vuông).
            SetEulerCurve(clip, ArmLPath, new[]
            {
                (0f, new Vector3(0f, 0f, 6f)),
                (tCrouch, new Vector3(44f, 0f, 18f)),
                (tTakeoff, new Vector3(-68f, 0f, 52f)),
                (tApex, new Vector3(-60f, 0f, 58f)),
                (tEnd, new Vector3(-52f, 0f, 46f)),
            });
            SetEulerCurve(clip, ArmRPath, new[]
            {
                (0f, new Vector3(0f, 0f, -6f)),
                (tCrouch, new Vector3(44f, 0f, -18f)),
                (tTakeoff, new Vector3(-68f, 0f, -52f)),
                (tApex, new Vector3(-60f, 0f, -58f)),
                (tEnd, new Vector3(-52f, 0f, -46f)),
            });
            // Chân co nhẹ khi nhún rồi đạp duỗi / vung tự nhiên trên không.
            SetEulerCurve(clip, LegLPath, new[]
            {
                (0f, Vector3.zero),
                (tCrouch, new Vector3(-22f, 0f, 0f)),
                (tTakeoff, new Vector3(36f, 0f, 0f)),
                (tApex, new Vector3(-24f, 0f, 0f)),
                (tEnd, new Vector3(22f, 0f, 0f)),
            });
            SetEulerCurve(clip, LegRPath, new[]
            {
                (0f, Vector3.zero),
                (tCrouch, new Vector3(-22f, 0f, 0f)),
                (tTakeoff, new Vector3(-16f, 0f, 0f)),
                (tApex, new Vector3(32f, 0f, 0f)),
                (tEnd, new Vector3(-18f, 0f, 0f)),
            });

            SetLoop(clip, false);
            return clip;
        }

        static void SetPosCurve(AnimationClip clip, string path, (float t, Vector3 v)[] keys)
        {
            var cx = new AnimationCurve();
            var cy = new AnimationCurve();
            var cz = new AnimationCurve();
            foreach (var (t, v) in keys)
            {
                cx.AddKey(t, v.x);
                cy.AddKey(t, v.y);
                cz.AddKey(t, v.z);
            }
            SmoothKeys(cx); SmoothKeys(cy); SmoothKeys(cz);
            clip.SetCurve(path, typeof(Transform), "localPosition.x", cx);
            clip.SetCurve(path, typeof(Transform), "localPosition.y", cy);
            clip.SetCurve(path, typeof(Transform), "localPosition.z", cz);
        }

        static void SetEulerCurve(AnimationClip clip, string path, (float t, Vector3 euler)[] keys)
        {
            var cx = new AnimationCurve();
            var cy = new AnimationCurve();
            var cz = new AnimationCurve();
            foreach (var (t, e) in keys)
            {
                cx.AddKey(t, e.x);
                cy.AddKey(t, e.y);
                cz.AddKey(t, e.z);
            }
            SmoothKeys(cx); SmoothKeys(cy); SmoothKeys(cz);
            clip.SetCurve(path, typeof(Transform), "localEulerAnglesRaw.x", cx);
            clip.SetCurve(path, typeof(Transform), "localEulerAnglesRaw.y", cy);
            clip.SetCurve(path, typeof(Transform), "localEulerAnglesRaw.z", cz);
        }

        static void SmoothKeys(AnimationCurve curve)
        {
            for (int i = 0; i < curve.length; i++)
            {
                AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.Auto);
                AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.Auto);
            }
        }

        static void SetLoop(AnimationClip clip, bool loop)
        {
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = loop;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
        }

        static AnimationClip SaveClip(AnimationClip clip, string path)
        {
            var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (existing != null)
            {
                EditorUtility.CopySerialized(clip, existing);
                Object.DestroyImmediate(clip);
                EditorUtility.SetDirty(existing);
                return existing;
            }
            AssetDatabase.CreateAsset(clip, path);
            return clip;
        }

        static void BuildRiggedDemoPrefab(
            string sourceMeshPath,
            string targetPrefabPath,
            string prefabName,
            RuntimeAnimatorController controller,
            Material defaultMat)
        {
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(sourceMeshPath);
            if (mesh == null)
            {
                Debug.LogError($"[CharacterDemo] Không tìm thấy mesh tại '{sourceMeshPath}'.");
                return;
            }

            var root = CreateCleanAgentShell(prefabName, out var rig);
            try
            {
                var characterGo = new GameObject("character");
                characterGo.transform.SetParent(root.transform, false);
                characterGo.transform.localPosition = Vector3.zero;
                characterGo.transform.localRotation = Quaternion.identity;
                characterGo.transform.localScale = Vector3.one;

                var shaderRoot = new GameObject("ShaderRoot");
                shaderRoot.transform.SetParent(characterGo.transform, false);
                shaderRoot.transform.localPosition = Vector3.zero;
                shaderRoot.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                shaderRoot.transform.localScale = Vector3.one;

                var bones = BuildCrewArmature(characterGo.transform);

                var meshGo = new GameObject("Body");
                meshGo.transform.SetParent(characterGo.transform, false);
                meshGo.transform.localPosition = Vector3.zero;
                meshGo.transform.localRotation = new Quaternion(0.122749634f, 0f, 0f, 0.9924377f);
                meshGo.transform.localScale = Vector3.one;

                var smr = meshGo.AddComponent<SkinnedMeshRenderer>();
                smr.sharedMesh = mesh;
                smr.bones = bones;
                smr.rootBone = shaderRoot.transform;
                smr.sharedMaterials = defaultMat ? new[] { defaultMat } : new Material[0];
                smr.updateWhenOffscreen = false;

                var animator = characterGo.AddComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

                var baked = new Mesh();
                try
                {
                    smr.BakeMesh(baked);
                    var b = TransformMeshBounds(baked, meshGo.transform, characterGo.transform);
                    float rawHeight = Mathf.Max(0.01f, b.size.y);
                    float scale = TargetCharacterHeight / rawHeight;
                    characterGo.transform.localScale = Vector3.one * scale;
                    characterGo.transform.localPosition = new Vector3(-b.center.x * scale, -b.min.y * scale, -b.center.z * scale);

                    smr.localBounds = TransformBoundsToRoot(b, shaderRoot.transform, characterGo.transform);
                    rig.bodyHalfSize = Mathf.Max(b.extents.x, b.extents.z) * scale;
                    rig.bodyHeight = b.size.y * scale;
                }
                finally
                {
                    Object.DestroyImmediate(baked);
                }

                rig.body = smr;
                rig.animator = animator;

                PrefabUtility.SaveAsPrefabAsset(root, targetPrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        static GameObject CreateCleanAgentShell(string name, out AgentRig rig)
        {
            var original = AssetDatabase.LoadAssetAtPath<GameObject>(OriginalAgentPath);
            var go = Object.Instantiate(original);
            go.name = name;
            rig = go.GetComponent<AgentRig>();

            if (rig.dust != null)
            {
                var dustTr = rig.dust.transform;
                var localPos = dustTr.localPosition;
                var localRot = dustTr.localRotation;
                var localScale = dustTr.localScale;
                dustTr.SetParent(go.transform, false);
                dustTr.localPosition = localPos;
                dustTr.localRotation = localRot;
                dustTr.localScale = localScale;
            }

            if (rig.body != null)
            {
                Transform topBranch = rig.body.transform;
                while (topBranch.parent != null && topBranch.parent != go.transform)
                    topBranch = topBranch.parent;
                if (topBranch != go.transform)
                    Object.DestroyImmediate(topBranch.gameObject);
            }

            return go;
        }

        static Transform[] BuildCrewArmature(Transform parent)
        {
            var armature = MakeBone("Armature", parent,
                Vector3.zero,
                new Quaternion(-0.7071068f, 0f, 0f, 0.7071067f),
                new Vector3(100f, 100f, 100f));

            var all = MakeBone("all", armature,
                Vector3.zero,
                new Quaternion(0.99999994f, 0f, 0f, -0.00030866035f),
                Vector3.one);

            var bone001 = MakeBone("Bone.001", all,
                new Vector3(0f, -3.9525235e-6f, -0.006402279f),
                new Quaternion(-0.707325f, 0f, 0f, 0.7068885f),
                new Vector3(1f, 0.9999999f, 0.9999999f));

            var bone002L = MakeBone("Bone.002.L", bone001,
                new Vector3(-0.0012669383f, -0.0011860239f, 1.3654898e-10f),
                new Quaternion(-0.0001577057f, -0.40255052f, 0.91525304f, 0.016279526f),
                new Vector3(1.0000126f, 1f, 1f));

            var bone002L001 = MakeBone("Bone.002.L.001", bone002L,
                new Vector3(-9.778887e-11f, 0.004816911f, -3.6437994e-10f),
                new Quaternion(0.70705223f, 0.008802653f, 0.008803206f, 0.70705175f),
                new Vector3(1.0000001f, 1f, 1.0000001f));

            MakeBone("Bone.002.L.001_end", bone002L001,
                new Vector3(0f, 0.0018972257f, 0f),
                Quaternion.identity,
                Vector3.one);

            var bone002R = MakeBone("Bone.002.R", bone001,
                new Vector3(0.0012669383f, -0.0011860239f, 1.3654898e-10f),
                new Quaternion(0.019889656f, 0.28397787f, 0.9555705f, -0.07645873f),
                new Vector3(1.0000125f, 1.0000002f, 1f));

            var bone002R001 = MakeBone("Bone.002.R.001", bone002R,
                new Vector3(-7.4505804e-11f, 0.0048169103f, 1.1525116e-10f),
                new Quaternion(0.70705223f, -0.008802657f, -0.008803212f, 0.70705175f),
                new Vector3(0.99999994f, 0.99999994f, 0.99999994f));

            MakeBone("Bone.002.R.001_end", bone002R001,
                new Vector3(0f, 0.0018972257f, 0f),
                Quaternion.identity,
                Vector3.one);

            var bone003R = MakeBone("Bone.003.R", bone001,
                new Vector3(0f, -0.0002509642f, -0.0002291009f),
                new Quaternion(0.67437464f, 0.003414215f, -0.0030420695f, 0.73837525f),
                new Vector3(0.99999994f, 1.0000001f, 1.0000001f));

            MakeBone("Bone.003.R_end", bone003R,
                new Vector3(0f, 0.0049372236f, 0f),
                Quaternion.identity,
                Vector3.one);

            return new[] { all, bone001, bone002L, bone002L001, bone003R, bone002R, bone002R001 };
        }

        static Transform MakeBone(string name, Transform parent, Vector3 pos, Quaternion rot, Vector3 scale)
        {
            var go = new GameObject(name);
            var tr = go.transform;
            tr.SetParent(parent, false);
            tr.localPosition = pos;
            tr.localRotation = rot;
            tr.localScale = scale;
            return tr;
        }

        static RuntimeAnimatorController BuildCrewAnimatorController()
        {
            var idleClip = AssetDatabase.LoadAssetAtPath<AnimationClip>(DemoAnimFolder + "/crew_idle_hold.anim");
            var runClip = AssetDatabase.LoadAssetAtPath<AnimationClip>(DemoAnimFolder + "/run_0.anim");
            var jumpClip = AssetDatabase.LoadAssetAtPath<AnimationClip>(DemoAnimFolder + "/jump.anim");

            if (AssetDatabase.LoadAssetAtPath<AnimatorController>(CrewControllerPath) != null)
                AssetDatabase.DeleteAsset(CrewControllerPath);

            var controller = AnimatorController.CreateAnimatorControllerAtPath(CrewControllerPath);
            controller.AddParameter("Run", AnimatorControllerParameterType.Bool);
            controller.AddParameter("Run Start", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Jump", AnimatorControllerParameterType.Trigger);

            var sm = controller.layers[0].stateMachine;
            var idleState = sm.AddState("Idle");
            idleState.motion = idleClip;
            sm.defaultState = idleState;

            var runState = sm.AddState("Run");
            runState.motion = runClip;
            runState.speed = 1.6f;

            var jumpState = sm.AddState("Jump");
            jumpState.motion = jumpClip;
            jumpState.speed = 1.5f;

            var toRun = sm.AddAnyStateTransition(runState);
            toRun.AddCondition(AnimatorConditionMode.If, 0f, "Run Start");
            toRun.hasExitTime = false;
            toRun.duration = 0.04f;
            toRun.canTransitionToSelf = true;

            var runToIdle = runState.AddTransition(idleState);
            runToIdle.AddCondition(AnimatorConditionMode.IfNot, 0f, "Run");
            runToIdle.hasExitTime = false;
            runToIdle.duration = 0.06f;

            var toJump = sm.AddAnyStateTransition(jumpState);
            toJump.AddCondition(AnimatorConditionMode.If, 0f, "Jump");
            toJump.hasExitTime = false;
            toJump.duration = 0.03f;
            toJump.canTransitionToSelf = false;

            EditorUtility.SetDirty(controller);
            return controller;
        }

        static Bounds TransformMeshBounds(Mesh baked, Transform from, Transform to)
        {
            var verts = baked.vertices;
            if (verts == null || verts.Length == 0)
                return new Bounds(Vector3.up * 0.5f, Vector3.one);

            var b = new Bounds(to.InverseTransformPoint(from.TransformPoint(verts[0])), Vector3.zero);
            for (int i = 1; i < verts.Length; i++)
                b.Encapsulate(to.InverseTransformPoint(from.TransformPoint(verts[i])));
            return b;
        }

        static Bounds TransformBoundsToRoot(Bounds sourceInParent, Transform rootBone, Transform parent)
        {
            var min = sourceInParent.min;
            var max = sourceInParent.max;
            var corners = new[]
            {
                new Vector3(min.x, min.y, min.z), new Vector3(max.x, min.y, min.z),
                new Vector3(min.x, max.y, min.z), new Vector3(max.x, max.y, min.z),
                new Vector3(min.x, min.y, max.z), new Vector3(max.x, min.y, max.z),
                new Vector3(min.x, max.y, max.z), new Vector3(max.x, max.y, max.z),
            };
            var result = new Bounds(rootBone.InverseTransformPoint(parent.TransformPoint(corners[0])), Vector3.zero);
            for (int i = 1; i < corners.Length; i++)
                result.Encapsulate(rootBone.InverseTransformPoint(parent.TransformPoint(corners[i])));
            return result;
        }

        static void SwitchVisualsAgent(string prefabPath, string label)
        {
            var visuals = AssetDatabase.LoadAssetAtPath<VisualsSO>(VisualsPath);
            var agent = AssetDatabase.LoadAssetAtPath<AgentRig>(prefabPath);
            if (visuals == null || agent == null)
            {
                Debug.LogError($"[CharacterDemo] Thiếu asset: visuals={visuals != null}, agent={agent != null} ({prefabPath})");
                return;
            }

            visuals.agentPrefab = agent;
            EditorUtility.SetDirty(visuals);
            AssetDatabase.SaveAssets();
            Debug.Log($"[CharacterDemo] Đã chuyển HoleOutVisuals.agentPrefab sang: {label} ({prefabPath}).");
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path)?.Replace("\\", "/");
            var leaf = Path.GetFileName(path);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
                EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
