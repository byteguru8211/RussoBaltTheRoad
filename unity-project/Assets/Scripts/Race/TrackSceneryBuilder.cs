using System.Collections.Generic;
using UnityEngine;

public static class TrackSceneryBuilder
{
    private sealed class CullableTree
    {
        public GameObject root;
        public LODGroup lodGroup;
        public MeshRenderer[] renderers;
        public bool visible;
        public bool initialized;
        public float staggerMeters;
    }

    private static readonly List<CullableTree> cullableTrees = new List<CullableTree>();
    private static readonly Dictionary<string, GameObject[]> lodSourceCache = new Dictionary<string, GameObject[]>();

    public static void Build(Transform parent, TrackEnvironmentProfile profile, TrackBuilder builder, TrackTerrainBuilder terrain, System.Random random, Material snowMaterial, Material rockMaterial, Material stoneMaterial, Material warmStoneMaterial, Material roofMaterial, Material glassMaterial, Material woodMaterial, Material foliageMaterial, Material sailMaterial, Material metalMaterial, Material lampMaterial, Material seaMaterial, Material groundMaterial)
    {
        IReadOnlyList<Vector3> samples = builder.Samples;
        string scenery = string.IsNullOrWhiteSpace(builder.track.scenery) ? "forest" : builder.track.scenery.ToLowerInvariant();
        CreateTrees(parent, profile, builder, terrain, random, scenery, snowMaterial, woodMaterial, foliageMaterial);
        CreateRocks(parent, profile, builder, terrain, random, rockMaterial);
        CreateBushes(parent, profile, builder, terrain, random, foliageMaterial);
        CreateBuildings(parent, profile, builder, terrain, random, scenery, stoneMaterial, warmStoneMaterial, roofMaterial, glassMaterial);
        CreateHorizon(parent, profile, terrain, terrain.Center, random);
        if (profile.seaEnabled) CreateSea(parent, profile, terrain.Center, seaMaterial, builder);
        else CreateDistantGround(parent, terrain.Center, groundMaterial);
        if (profile.harborEnabled) CreateHarbor(parent, profile, samples, terrain, random, stoneMaterial, woodMaterial, sailMaterial, metalMaterial, lampMaterial);
        if (profile.id == "drift_ring") CreateDriftArena(parent, profile, builder, terrain, random, metalMaterial);
    }

    private static void CreateTrees(Transform parent, TrackEnvironmentProfile profile, TrackBuilder builder, TrackTerrainBuilder terrain, System.Random random, string scenery, Material snowMaterial, Material woodMaterial, Material foliageMaterial)
    {
        IReadOnlyList<Vector3> samples = builder.Samples;
        float halfRoadWidth = builder.track.roadWidth * 0.5f;
        float density = scenery switch
        {
            "town" => 0.55f,
            "speedway" => 0.7f,
            "coast" => 0.8f,
            _ => 1f
        };
        int treeCount = Mathf.Max(12, Mathf.RoundToInt(profile.treeCount * density));
        int clusterCount = profile.treeClusterCount > 0 ? Mathf.Clamp(profile.treeClusterCount, 3, 12) : 7;
        float clusterRadius = profile.treeClusterRadius > 0f ? profile.treeClusterRadius : 34f;
        List<Vector3> clusters = new List<Vector3>();
        List<Vector3> occupied = new List<Vector3>();
        float minimumZ = profile.seaEnabled ? profile.coastlineZ + 5f : float.NegativeInfinity;
        for (int i = 0; i < clusterCount; i++)
        {
            if (TryFindSceneryPosition(samples, terrain, random, builder, halfRoadWidth + profile.shoulderWidth + 9f,
                Mathf.Max(12f, profile.sceneryOffsetMin), Mathf.Max(18f, profile.sceneryOffsetMax), occupied, 16f,
                minimumZ, false, Vector3.zero, clusterRadius, out Vector3 cluster))
            {
                clusters.Add(cluster);
                occupied.Add(cluster);
            }
        }
        for (int i = 0; i < treeCount; i++)
        {
            bool clustered = clusters.Count > 0 && random.NextDouble() < 0.58f;
            Vector3 cluster = clustered ? clusters[random.Next(clusters.Count)] : Vector3.zero;
            if (!TryFindSceneryPosition(samples, terrain, random, builder, halfRoadWidth + profile.shoulderWidth + profile.barrierOffset + 1.2f,
                profile.sceneryOffsetMin, profile.sceneryOffsetMax, occupied, 4.2f, minimumZ, clustered, cluster, clusterRadius, out Vector3 position)) continue;
            position.y = terrain.SampleHeight(position);
            string resource = SelectTreeResource(profile, scenery, random);
            GameObject prefab = Resources.Load<GameObject>($"Environment/ReleaseKit/{ReleaseTreeResource(resource)}");
            if (prefab == null) prefab = Resources.Load<GameObject>($"Environment/{resource}");
            GameObject tree;
            if (prefab != null)
            {
                tree = InstantiateAsset(prefab, position, Quaternion.Euler(0f, random.Next(0, 360), 0f), parent);
                float scale = TrackMeshBuilder.RandomRange(random, profile.treeScaleMin, profile.treeScaleMax);
                tree.transform.localScale = prefab.transform.localScale * scale;
                GroundInstance(tree, terrain);
            }
            else
            {
                tree = CreateFallbackTree(parent, position, random, resource == "Birch", woodMaterial, foliageMaterial);
            }
            tree.name = "Tree_" + resource + "_" + i.ToString("000");
            SetStatic(tree);
            if (!HasRoadClearance(tree, builder, true))
            {
                if (Application.isPlaying) Object.Destroy(tree);
                else Object.DestroyImmediate(tree);
                continue;
            }
            occupied.Add(position);
            bool conifer = resource == "Pine" || resource == "Conifer";
            // Snow-covered ground means winter: only conifers keep their needles, and they carry
            // snow on every tier instead of an odd white pom-pom on the crown.
            float snowChance = profile.snowCoveredGround ? 1f : profile.treeSnowChance;
            if (conifer && snowChance > 0f && random.NextDouble() < snowChance)
                AddSnowCap(tree, random, snowMaterial, true);
            RegisterTreeCulling(tree);
        }
    }

    private static string SelectTreeResource(TrackEnvironmentProfile profile, string scenery, System.Random random)
    {
        // In winter a bare deciduous tree has no green crown to show, so only conifers are placed.
        if (profile.snowCoveredGround)
            return "Pine";
        if (scenery == "coast" || scenery == "town" || scenery == "speedway")
        {
            string[] biomeTrees = scenery == "coast" ? new[] { "Oak", "Birch", "Oak", "Pine" } : new[] { "Oak", "Birch" };
            return biomeTrees[random.Next(biomeTrees.Length)];
        }
        return profile.treeResources != null && profile.treeResources.Length > 0 ? profile.treeResources[random.Next(profile.treeResources.Length)] : "Pine";
    }

    private static string ReleaseTreeResource(string resource)
    {
        return resource.ToLowerInvariant() switch
        {
            "pine" or "conifer" => "Tree_Conifer_Detailed_01",
            "birch" => "Tree_Birch_Detailed_01",
            "oak" or "broadleaf" => "Tree_Oak_Detailed_01",
            _ => resource
        };
    }

    private static GameObject CreateFallbackTree(Transform parent, Vector3 position, System.Random random, bool birch, Material woodMaterial, Material foliageMaterial)
    {
        List<Vector3> trunkVertices = new List<Vector3>();
        List<Vector2> trunkUvs = new List<Vector2>();
        List<int> trunkTriangles = new List<int>();
        List<Vector3> crownVertices = new List<Vector3>();
        List<Vector2> crownUvs = new List<Vector2>();
        List<int> crownTriangles = new List<int>();
        float height = TrackMeshBuilder.RandomRange(random, 4.5f, 7.5f);
        TrackMeshBuilder.AddCylinder(trunkVertices, trunkUvs, trunkTriangles, position + Vector3.up * height * 0.35f, 0.2f, 0.12f, height * 0.7f, 7, Quaternion.identity);
        if (birch)
        {
            TrackMeshBuilder.AddRock(crownVertices, crownUvs, crownTriangles, position + Vector3.up * height * 0.78f, new Vector3(1.7f, 2.1f, 1.6f), random.Next());
        }
        else
        {
            for (int i = 0; i < 3; i++)
            {
                float coneHeight = height * (0.48f - i * 0.07f);
                float radius = height * (0.25f - i * 0.045f);
                TrackMeshBuilder.AddCylinder(crownVertices, crownUvs, crownTriangles, position + Vector3.up * height * (0.48f + i * 0.17f), radius, 0f, coneHeight, 9, Quaternion.identity);
            }
        }
        GameObject tree = new GameObject("Tree_Fallback");
        tree.transform.SetParent(parent, false);
        Mesh trunk = TrackMeshBuilder.Create("TreeTrunk", trunkVertices, trunkUvs, new[] { trunkTriangles }, new[] { woodMaterial });
        Mesh crown = TrackMeshBuilder.Create("TreeCrown", crownVertices, crownUvs, new[] { crownTriangles }, new[] { foliageMaterial });
        TrackMeshBuilder.CreateObject("Trunk", trunk, new[] { woodMaterial }, tree.transform, false, true);
        TrackMeshBuilder.CreateObject("Crown", crown, new[] { foliageMaterial }, tree.transform, false, true);
        return tree;
    }

    private static void AddSnowCap(GameObject tree, System.Random random, Material snowMaterial, bool conifer)
    {
        Bounds bounds = GetBounds(tree);
        if (float.IsNaN(bounds.extents.sqrMagnitude) || bounds.size.y < 1f) return;
        List<Vector3> vertices = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        List<int> triangles = new List<int>();
        Vector3 lossyScale = tree.transform.lossyScale;
        Quaternion localTreeRotation = Quaternion.Inverse(tree.transform.rotation);
        float localHeightScale = Mathf.Max(0.001f, lossyScale.y);
        float localRadiusScale = Mathf.Max(0.001f, Mathf.Max(lossyScale.x, lossyScale.z));
        // Four thin snow shells hugging the conifer's tiers read as snow-laden branches,
        // while the dark needles stay visible between them.
        int layers = conifer ? 4 : 1;
        for (int layer = 0; layer < layers; layer++)
        {
            float along = conifer ? 0.40f + layer * 0.16f : 0.86f;
            float layerRadius = bounds.size.x * (conifer ? 0.20f - layer * 0.038f : 0.18f);
            float layerHeight = bounds.size.y * (conifer ? 0.115f : 0.10f);
            float worldY = Mathf.Lerp(bounds.min.y, bounds.max.y, along);
            Vector3 worldCenter = new Vector3(bounds.center.x, worldY, bounds.center.z);
            Quaternion worldRotation = Quaternion.Euler(0f, random.Next(0, 360), 0f);
            Vector3 localCenter = tree.transform.InverseTransformPoint(worldCenter);
            Quaternion localRotation = localTreeRotation * worldRotation;
            TrackMeshBuilder.AddCylinder(vertices, uvs, triangles, localCenter,
                layerRadius / localRadiusScale, layerRadius * 0.18f / localRadiusScale,
                layerHeight / localHeightScale, 10, localRotation);
        }
        Mesh mesh = TrackMeshBuilder.Create("SnowCap", vertices, uvs, new[] { triangles }, new[] { snowMaterial });
        TrackMeshBuilder.CreateObject("SnowCap", mesh, new[] { snowMaterial }, tree.transform, false, false);
    }

    private static bool TryFindSceneryPosition(IReadOnlyList<Vector3> samples, TrackTerrainBuilder terrain, System.Random random, TrackBuilder builder, float minimumRoadDistance, float minimumOffset, float maximumOffset, List<Vector3> occupied, float occupiedSpacing, float minimumZ, bool clustered, Vector3 clusterCenter, float clusterRadius, out Vector3 result)
    {
        result = Vector3.zero;
        for (int attempt = 0; attempt < 32; attempt++)
        {
            int sample = clustered ? NearestSampleIndex(samples, clusterCenter) : random.Next(samples.Count);
            Vector3 point = samples[sample];
            Vector3 tangent = samples[(sample + 1) % samples.Count] - point;
            Vector3 right = Vector3.Cross(Vector3.up, tangent.normalized).normalized;
            int side = random.Next(2) == 0 ? -1 : 1;
            Vector3 candidate = point + right * side * TrackMeshBuilder.RandomRange(random, minimumOffset, maximumOffset);
            if (clustered && (candidate - clusterCenter).sqrMagnitude > clusterRadius * clusterRadius) continue;
            if (builder.RoadDistanceAt(candidate) < minimumRoadDistance || candidate.z < minimumZ || builder.IsStartSafeZone(candidate)) continue;
            bool clear = true;
            foreach (Vector3 other in occupied)
            {
                if ((other - candidate).sqrMagnitude < occupiedSpacing * occupiedSpacing)
                {
                    clear = false;
                    break;
                }
            }
            if (!clear) continue;
            result = candidate;
            return true;
        }
        return false;
    }

    private static int NearestSampleIndex(IReadOnlyList<Vector3> samples, Vector3 position)
    {
        int nearest = 0;
        float best = float.PositiveInfinity;
        for (int i = 0; i < samples.Count; i++)
        {
            float candidate = (samples[i] - position).sqrMagnitude;
            if (candidate >= best) continue;
            best = candidate;
            nearest = i;
        }
        return nearest;
    }

    private static void CreateRocks(Transform parent, TrackEnvironmentProfile profile, TrackBuilder builder, TrackTerrainBuilder terrain, System.Random random, Material rockMaterial)
    {
        if (profile.rockCount <= 0) return;
        IReadOnlyList<Vector3> samples = builder.Samples;
        float halfRoadWidth = builder.track.roadWidth * 0.5f;
        List<Vector3> vertices = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        List<int> triangles = new List<int>();
        List<Vector3> occupied = new List<Vector3>();
        for (int i = 0; i < profile.rockCount; i++)
        {
            Vector3 scale = new Vector3(TrackMeshBuilder.RandomRange(random, 0.8f, 2.8f), TrackMeshBuilder.RandomRange(random, 0.9f, 3.4f), TrackMeshBuilder.RandomRange(random, 0.8f, 2.6f));
            float rockRadius = Mathf.Max(scale.x, scale.z) * 1.2f + 0.65f;
            Vector3 position;
            if (!TryFindSceneryPosition(samples, terrain, random, builder, halfRoadWidth + profile.shoulderWidth + profile.barrierOffset + rockRadius, 9f, 44f, occupied, 3.5f, float.NegativeInfinity, false, Vector3.zero, 0f, out position)) continue;
            occupied.Add(position);
            position.y = terrain.SampleHeight(position);
            TrackMeshBuilder.AddRock(vertices, uvs, triangles, position + Vector3.up * scale.y * 0.12f, scale, profile.seed + i * 31);
        }
        Mesh mesh = TrackMeshBuilder.Create("AlpineRocks", vertices, uvs, new[] { triangles }, new[] { rockMaterial });
        TrackMeshBuilder.CreateObject("Rocks", mesh, new[] { rockMaterial }, parent, true, true);
    }

    private static void CreateBushes(Transform parent, TrackEnvironmentProfile profile, TrackBuilder builder, TrackTerrainBuilder terrain, System.Random random, Material foliageMaterial)
    {
        IReadOnlyList<Vector3> samples = builder.Samples;
        float halfRoadWidth = builder.track.roadWidth * 0.5f;
        List<Vector3> vertices = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        List<int> triangles = new List<int>();
        List<Vector3> occupied = new List<Vector3>();
        int count = Mathf.Max(80, profile.treeCount / 2);
        for (int i = 0; i < count; i++)
        {
            Vector3 scale = new Vector3(TrackMeshBuilder.RandomRange(random, 0.7f, 1.9f), TrackMeshBuilder.RandomRange(random, 0.5f, 1.4f), TrackMeshBuilder.RandomRange(random, 0.7f, 1.9f));
            float radius = Mathf.Max(scale.x, scale.z) * 0.65f + 0.35f;
            Vector3 position;
            if (!TryFindSceneryPosition(samples, terrain, random, builder, halfRoadWidth + profile.shoulderWidth + profile.barrierOffset + radius, 9f, 34f, occupied, 2.8f, float.NegativeInfinity, false, Vector3.zero, 0f, out position)) continue;
            occupied.Add(position);
            position.y = terrain.SampleHeight(position) + 0.05f;
            TrackMeshBuilder.AddRock(vertices, uvs, triangles, position + Vector3.up * scale.y * 0.12f, scale, profile.seed + 7000 + i * 17);
        }
        Mesh mesh = TrackMeshBuilder.Create("RoadsideShrubs", vertices, uvs, new[] { triangles }, new[] { foliageMaterial });
        // Bushes are soft vegetation. A merged mesh collider over every shrub made rivals stop
        // dead on an invisible wall at the shoulder, so shrubs are visual only.
        TrackMeshBuilder.CreateObject("RoadsideShrubs", mesh, new[] { foliageMaterial }, parent, false, true);
    }

    private static void CreateBuildings(Transform parent, TrackEnvironmentProfile profile, TrackBuilder builder, TrackTerrainBuilder terrain, System.Random random, string scenery, Material stoneMaterial, Material warmStoneMaterial, Material roofMaterial, Material glassMaterial)
    {
        IReadOnlyList<Vector3> samples = builder.Samples;
        float halfRoadWidth = builder.track.roadWidth * 0.5f;
        bool coastal = profile.seaEnabled || scenery == "coast" || scenery == "town";
        GameObject prefab = Resources.Load<GameObject>(coastal
            ? "Environment/ReleaseKit/Building_Townhouse_Detailed_01"
            : "Environment/ReleaseKit/Building_Log_Cabin_Detailed_01");
        if (prefab == null) prefab = Resources.Load<GameObject>($"Environment/{profile.buildingResource}");
        List<Vector3> occupied = new List<Vector3>();
        int buildingCount = Mathf.Max(2, Mathf.RoundToInt(profile.buildingCount * (scenery == "speedway" ? 0.7f : 1f)));
        for (int i = 0; i < buildingCount; i++)
        {
            Vector3 position;
            if (!TryFindSceneryPosition(samples, terrain, random, builder, halfRoadWidth + profile.shoulderWidth + 6f, 14f, 32f, occupied, 8f, profile.seaEnabled ? profile.coastlineZ + 8f : float.NegativeInfinity, false, Vector3.zero, 0f, out position)) continue;
            occupied.Add(position);
            position.y = terrain.SampleHeight(position);
            int nearestIndex = NearestSampleIndex(samples, position);
            Vector3 point = samples[nearestIndex];
            Vector3 tangent = samples[(nearestIndex + 1) % samples.Count] - point;
            Vector3 right = Vector3.Cross(Vector3.up, tangent.normalized).normalized;
            int side = Vector3.Dot(position - point, right) < 0f ? -1 : 1;
            Quaternion rotation = Quaternion.LookRotation(-right * side, Vector3.up);
            GameObject building;
            if (prefab != null)
            {
                building = InstantiateAsset(prefab, position, rotation, parent);
                float width = TrackMeshBuilder.RandomRange(random, 0.85f, 1.25f);
                float height = coastal ? TrackMeshBuilder.RandomRange(random, 1.25f, 2.15f) : TrackMeshBuilder.RandomRange(random, 0.9f, 1.2f);
                Vector3 prefabScale = prefab.transform.localScale;
                building.transform.localScale = new Vector3(prefabScale.x * width, prefabScale.y * width, prefabScale.z * height);
                GroundInstance(building, terrain);
                if (coastal) ApplyStoneBuildingMaterials(building, stoneMaterial, warmStoneMaterial, roofMaterial, glassMaterial, random);
            }
            else
            {
                building = CreateFallbackBuilding(parent, position, rotation, random, coastal, stoneMaterial, warmStoneMaterial, roofMaterial, glassMaterial);
            }
            building.name = "Building_" + i.ToString("000");
            SetStatic(building);
            if (!HasRoadClearance(building, builder, true))
            {
                if (Application.isPlaying) Object.Destroy(building);
                else Object.DestroyImmediate(building);
            }
        }
    }

    private static void ApplyStoneBuildingMaterials(GameObject building, Material stone, Material warmStone, Material roof, Material glass, System.Random random)
    {
        foreach (MeshRenderer renderer in building.GetComponentsInChildren<MeshRenderer>(true))
        {
            Material[] materials = renderer.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
            {
                string sourceName = materials[i] != null ? materials[i].name.ToLowerInvariant() : "";
                if (sourceName.Contains("glass") || sourceName.Contains("window")) materials[i] = glass;
                else if (sourceName.Contains("roof") || sourceName.Contains("iron")) materials[i] = roof;
                else materials[i] = random.Next(3) == 0 ? warmStone : stone;
            }
            renderer.sharedMaterials = materials;
        }
    }

    private static GameObject CreateFallbackBuilding(Transform parent, Vector3 position, Quaternion rotation, System.Random random, bool coastal, Material stone, Material warmStone, Material roof, Material glass)
    {
        GameObject building = new GameObject("Building_Fallback");
        building.transform.SetParent(parent, false);
        List<Vector3> vertices = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        List<int> walls = new List<int>();
        List<int> roofs = new List<int>();
        List<int> windows = new List<int>();
        float width = TrackMeshBuilder.RandomRange(random, 5f, 8f);
        float depth = TrackMeshBuilder.RandomRange(random, 5f, 9f);
        float height = TrackMeshBuilder.RandomRange(random, coastal ? 7f : 4f, coastal ? 13f : 6f);
        TrackMeshBuilder.AddBox(vertices, uvs, walls, position + Vector3.up * height * 0.5f, rotation, new Vector3(width, height, depth));
        TrackMeshBuilder.AddBox(vertices, uvs, roofs, position + Vector3.up * (height + 0.2f), rotation, new Vector3(width + 0.5f, 0.4f, depth + 0.5f));
        int floors = Mathf.Max(1, Mathf.FloorToInt(height / 3f));
        for (int floor = 0; floor < floors; floor++)
        {
            for (int column = -1; column <= 1; column++)
            {
                Vector3 windowPosition = position + rotation * new Vector3(column * width * 0.27f, 1.8f + floor * 2.8f, -depth * 0.51f);
                TrackMeshBuilder.AddBox(vertices, uvs, windows, windowPosition, rotation, new Vector3(0.8f, 1.2f, 0.08f));
            }
        }
        Mesh mesh = TrackMeshBuilder.Create("StoneBuilding", vertices, uvs, new[] { walls, roofs, windows }, new[] { stone, roof, glass });
        TrackMeshBuilder.CreateObject("BuildingMesh", mesh, new[] { random.Next(2) == 0 ? stone : warmStone, roof, glass }, building.transform, true, true);
        return building;
    }

    // The drift ring has its own furniture: tyre stacks mark the clipping points, banner gates
    // show where to initiate a slide, and a scoreboard faces the start straight.
    private static void CreateDriftArena(Transform parent, TrackEnvironmentProfile profile, TrackBuilder builder,
        TrackTerrainBuilder terrain, System.Random random, Material metalMaterial)
    {
        Material tyreMaterial = RaceMaterialFactory.CreateLit("DriftTyre", new Color(0.075f, 0.075f, 0.08f), 0.22f, 0.15f);
        Material bannerMaterial = RaceMaterialFactory.CreateUnlit("DriftBanner", new Color(0.78f, 0.55f, 0.22f));
        Material boardMaterial = RaceMaterialFactory.CreateLit("DriftBoard", new Color(0.86f, 0.83f, 0.72f), 0.18f, 0.1f);
        float half = builder.track.roadWidth * 0.5f;
        float length = Mathf.Max(120f, builder.TrackLength);

        // Tyre stacks every 18 m on the outside of the corner, alternating to both shoulders.
        List<Vector3> tyreVertices = new List<Vector3>();
        List<Vector2> tyreUvs = new List<Vector2>();
        List<int> tyreTriangles = new List<int>();
        // The first 120 m stay clear: a learner needs room to build speed before the first markers.
        for (float distance = 120f; distance < length - 20f; distance += 18f)
        {
            builder.FrameAtDistance(distance, out Vector3 point, out Vector3 tangent, out Vector3 right, out Vector3 normal);
            float turn = Vector3.SignedAngle(tangent, builder.TangentAtDistance(distance + 6f), Vector3.up);
            int side = turn > 0.5f ? -1 : 1;
            Vector3 position = point + right * side * (half + 4.2f) + normal * builder.RoadHeightOffsetAtDistance(distance);
            position.y = terrain.SampleHeight(position);
            for (int stack = 0; stack < 3; stack++)
            {
                TrackMeshBuilder.AddCylinder(tyreVertices, tyreUvs, tyreTriangles,
                    position + Vector3.up * (0.26f + stack * 0.3f), 0.58f, 0.58f, 0.3f, 12,
                    Quaternion.Euler(90f, 0f, 0f));
            }
        }
        Mesh tyres = TrackMeshBuilder.Create("DriftTyres", tyreVertices, tyreUvs, new[] { tyreTriangles }, new[] { tyreMaterial });
        TrackMeshBuilder.CreateObject("DriftTyres", tyres, new[] { tyreMaterial }, parent, true, true);

        // Four banner gates across the wide road.
        List<Vector3> gateVertices = new List<Vector3>();
        List<Vector2> gateUvs = new List<Vector2>();
        List<int> gatePosts = new List<int>();
        List<int> gateBanners = new List<int>();
        for (int gate = 0; gate < 4; gate++)
        {
            float distance = length * (0.12f + gate * 0.21f);
            builder.FrameAtDistance(distance, out Vector3 point, out Vector3 tangent, out Vector3 right, out Vector3 normal);
            float offset = builder.RoadHeightOffsetAtDistance(distance);
            Quaternion rotation = Quaternion.LookRotation(tangent, normal);
            for (int side = -1; side <= 1; side += 2)
            {
                TrackMeshBuilder.AddBox(gateVertices, gateUvs, gatePosts,
                    point + right * side * (half + 2.2f) + normal * (offset + 2.5f), rotation,
                    new Vector3(0.24f, 5f, 0.24f));
            }
            TrackMeshBuilder.AddBox(gateVertices, gateUvs, gateBanners,
                point + normal * (offset + 5.15f), rotation, new Vector3(half * 2f + 4.8f, 1.15f, 0.16f));
        }
        Mesh gates = TrackMeshBuilder.Create("DriftGates", gateVertices, gateUvs, new[] { gatePosts, gateBanners }, new[] { metalMaterial, bannerMaterial });
        TrackMeshBuilder.CreateObject("DriftGates", gates, new[] { metalMaterial, bannerMaterial }, parent, true, true);

        // Scoreboard on the start straight.
        builder.FrameAtDistance(16f, out Vector3 boardPoint, out Vector3 boardTangent, out Vector3 boardRight, out Vector3 boardNormal);
        Vector3 boardBase = boardPoint - boardRight * (half + 7f) + boardNormal * builder.RoadHeightOffsetAtDistance(16f);
        boardBase.y = terrain.SampleHeight(boardBase);
        Quaternion boardRotation = Quaternion.LookRotation(boardRight, Vector3.up);
        List<Vector3> boardVertices = new List<Vector3>();
        List<Vector2> boardUvs = new List<Vector2>();
        List<int> boardPosts = new List<int>();
        List<int> boardFace = new List<int>();
        for (int side = -1; side <= 1; side += 2)
            TrackMeshBuilder.AddBox(boardVertices, boardUvs, boardPosts,
                boardBase + boardRotation * new Vector3(side * 2.1f, 2.1f, 0f), boardRotation, new Vector3(0.26f, 4.2f, 0.26f));
        TrackMeshBuilder.AddBox(boardVertices, boardUvs, boardFace,
            boardBase + boardRotation * new Vector3(0f, 4.8f, -0.1f), boardRotation, new Vector3(5.6f, 2.6f, 0.22f));
        Mesh board = TrackMeshBuilder.Create("DriftScoreboard", boardVertices, boardUvs, new[] { boardPosts, boardFace }, new[] { metalMaterial, boardMaterial });
        TrackMeshBuilder.CreateObject("DriftScoreboard", board, new[] { metalMaterial, boardMaterial }, parent, true, true);

        GameObject labelObject = new GameObject("DriftScoreboardLabel", typeof(RectTransform), typeof(Canvas));
        labelObject.transform.SetParent(parent, false);
        // The board's front points at the track, so the label sits on that side and is turned to
        // face out of it (UI text renders towards its canvas -Z).
        labelObject.transform.position = boardBase + boardRotation * new Vector3(0f, 4.8f, 0.24f);
        labelObject.transform.rotation = boardRotation * Quaternion.Euler(0f, 180f, 0f);
        labelObject.transform.localScale = Vector3.one * 0.011f;
        RectTransform labelRect = labelObject.GetComponent<RectTransform>();
        labelRect.sizeDelta = new Vector2(520f, 240f);
        Canvas labelCanvas = labelObject.GetComponent<Canvas>();
        labelCanvas.renderMode = RenderMode.WorldSpace;
        labelCanvas.sortingOrder = 2;
        UIUtils.Text(labelObject.transform, "DriftTitle", "ДРИФТ", 92, UITheme.Dark, TextAnchor.MiddleCenter,
            new Vector2(0f, 0.4f), new Vector2(1f, 0.92f), Vector2.zero, Vector2.zero, UITheme.TitleFont);
        UIUtils.Text(labelObject.transform, "DriftSub", "RUSSO-BALT  ·  1912", 34, UITheme.Brass, TextAnchor.MiddleCenter,
            new Vector2(0f, 0.06f), new Vector2(1f, 0.38f), Vector2.zero, Vector2.zero);
    }

    private static void CreateHorizon(Transform parent, TrackEnvironmentProfile profile, TrackTerrainBuilder terrain, Vector3 center, System.Random random)
    {
        if (profile == null) return;
        // The far end of the world is now a continuing countryside instead of a wall of peaks:
        // a fog band hides the terrain edge, three forest rows carry the eye outward, and a few
        // village silhouettes suggest that the country goes on behind them.
        float terrainHalf = terrain != null ? terrain.Size * 0.5f : 0f;
        float baseRadius = Mathf.Clamp(Mathf.Max(profile.horizonRadius, terrainHalf + 110f), 240f, 1380f);
        float baseHeight = profile.seaEnabled ? profile.seaLevel - 4f : -14f;
        CreateHorizonHaze(parent, profile, center, baseRadius + 90f, baseHeight);
        // Two belts of real tree cones between the playable ground and the skyline bands: they
        // give the horizon volume, so the world reads as continuing forest instead of a flat line.
        float forestRadius = Mathf.Max(terrainHalf + 26f, baseRadius - 95f);
        CreateDistantForest(parent, profile, center, forestRadius, baseHeight, random);
        // A second, hazier row of trees behind the first closes the skyline. Sawtooth bands were
        // removed: up close they read as a row of white teeth, not as a forest.
        CreateDistantForestRow(parent, profile, center, baseRadius + 40f, baseHeight, random, 210, 0.62f);
        if (!profile.seaEnabled)
            CreateDistantVillages(parent, profile, center, baseRadius + 20f, baseHeight, random);
    }

    // A ring of simple conifer cones, merged into one mesh. At this distance the silhouette is all
    // the eye needs, and a single draw call keeps it free.
    private static void CreateDistantForest(Transform parent, TrackEnvironmentProfile profile, Vector3 center,
        float radius, float baseHeight, System.Random random)
    {
        CreateDistantForestRow(parent, profile, center, radius, baseHeight, random, 220, 1f);
        CreateDistantForestRow(parent, profile, center, radius + 42f, baseHeight + 1f, random, 180, 0.82f);
    }

    private static void CreateDistantForestRow(Transform parent, TrackEnvironmentProfile profile, Vector3 center,
        float radius, float baseHeight, System.Random random, int count, float shade)
    {
        // A continuous, irregular forest wall plus a scattering of rounded crowns. Separate cones
        // in neat rows read as a picket fence of teeth; a soft mass reads as a real treeline.
        Color forest = Color.Lerp(new Color(0.12f, 0.18f, 0.10f), profile.fogColor, 0.26f + (1f - shade) * 0.22f);
        forest.a = 1f;
        Material bandMaterial = CreateRidgeMaterial("DistantForestBand", forest, profile.fogColor, false);
        const int segments = 256;
        List<Vector3> bandVertices = new List<Vector3>(segments * 2 + 2);
        List<Vector2> bandUvs = new List<Vector2>(segments * 2 + 2);
        List<int> bandTriangles = new List<int>(segments * 6);
        float phaseA = (float)random.NextDouble() * 6f;
        float phaseB = (float)random.NextDouble() * 6f;
        float baseTop = 9f + 22f * shade;
        for (int i = 0; i <= segments; i++)
        {
            float angle = i / (float)segments * Mathf.PI * 2f;
            float crest = 0.5f
                + 0.26f * Mathf.Sin(angle * 5f + phaseA)
                + 0.17f * Mathf.Sin(angle * 13f + phaseB)
                + 0.1f * Mathf.Sin(angle * 29f + phaseA * 1.7f)
                + 0.06f * Mathf.Sin(angle * 61f + phaseB * 0.6f);
            float top = baseHeight + 2f + baseTop * Mathf.Clamp01(crest);
            Vector3 direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            bandVertices.Add(center + direction * radius + Vector3.up * (baseHeight - 3f));
            bandVertices.Add(center + direction * radius + Vector3.up * top);
            bandUvs.Add(new Vector2(i / (float)segments, 0f));
            bandUvs.Add(new Vector2(i / (float)segments, 1f));
            if (i < segments)
            {
                int a = i * 2;
                bandTriangles.AddRange(new[] { a, a + 1, a + 2, a + 1, a + 3, a + 2 });
            }
        }
        Mesh bandMesh = TrackMeshBuilder.Create("DistantForestBand", bandVertices, bandUvs, new[] { bandTriangles }, new[] { bandMaterial });
        TrackMeshBuilder.CreateObject("DistantForestBand", bandMesh, new[] { bandMaterial }, parent, false, false);

        // Rounded crowns in front of the wall break its silhouette into separate trees.
        Material crownMaterial = RaceMaterialFactory.CreateLit("DistantForestCrowns", forest, 0.04f, 0f);
        List<Vector3> crownVertices = new List<Vector3>();
        List<Vector2> crownUvs = new List<Vector2>();
        List<int> crownTriangles = new List<int>();
        for (int i = 0; i < count / 2; i++)
        {
            float angle = (i + (float)random.NextDouble() * 0.9f) / (count * 0.5f) * Mathf.PI * 2f;
            float jitter = ((float)random.NextDouble() - 0.5f) * 44f;
            Vector3 position = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * (radius - 12f + jitter);
            position.y = baseHeight;
            float crownHeight = TrackMeshBuilder.RandomRange(random, 8f, 18f) * Mathf.Lerp(0.8f, 1.15f, shade);
            float crownWidth = crownHeight * TrackMeshBuilder.RandomRange(random, 0.75f, 1.2f);
            TrackMeshBuilder.AddRock(crownVertices, crownUvs, crownTriangles,
                position + Vector3.up * crownHeight * 0.45f,
                new Vector3(crownWidth, crownHeight * 0.6f, crownWidth), random.Next());
        }
        Mesh crownMesh = TrackMeshBuilder.Create("DistantForestCrowns", crownVertices, crownUvs, new[] { crownTriangles }, new[] { crownMaterial });
        TrackMeshBuilder.CreateObject("DistantForestCrowns", crownMesh, new[] { crownMaterial }, parent, false, false);
    }

    // A nearly fog-coloured band closes the gap between the playable ground and the sky. It has no
    // crest, so it reads as haze rather than as a mountain range.
    private static void CreateHorizonHaze(Transform parent, TrackEnvironmentProfile profile, Vector3 center,
        float radius, float baseHeight)
    {
        Color haze = Color.Lerp(profile.fogColor, profile.horizonFar, 0.16f);
        haze.a = 1f;
        Material material = CreateRidgeMaterial("HorizonHaze", Color.Lerp(haze, Color.black, 0.16f), haze, false);
        const int segments = 96;
        List<Vector3> vertices = new List<Vector3>(segments * 2 + 2);
        List<Vector2> uvs = new List<Vector2>(segments * 2 + 2);
        List<int> triangles = new List<int>(segments * 6);
        float height = 14f;
        for (int i = 0; i <= segments; i++)
        {
            float angle = i / (float)segments * Mathf.PI * 2f;
            Vector3 direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            vertices.Add(center + direction * radius + Vector3.up * baseHeight);
            vertices.Add(center + direction * radius + Vector3.up * (baseHeight + height));
            uvs.Add(new Vector2(i / (float)segments, 0f));
            uvs.Add(new Vector2(i / (float)segments, 1f));
            if (i < segments)
            {
                int a = i * 2;
                triangles.AddRange(new[] { a, a + 1, a + 2, a + 1, a + 3, a + 2 });
            }
        }
        Mesh mesh = TrackMeshBuilder.Create("HorizonHaze", vertices, uvs, new[] { triangles }, new[] { material });
        TrackMeshBuilder.CreateObject("HorizonHaze", mesh, new[] { material }, parent, false, false);
    }

    // Village silhouettes: a few clusters of houses, a church tower and a windmill in the far
    // fields. They are merged into two meshes with no colliders, so they cost almost nothing but
    // make the horizon feel inhabited.
    private static void CreateDistantVillages(Transform parent, TrackEnvironmentProfile profile, Vector3 center,
        float radius, float baseHeight, System.Random random)
    {
        Color tint = Color.Lerp(profile.horizonNear, profile.fogColor, 0.5f);
        tint.a = 1f;
        Material material = RaceMaterialFactory.CreateUnlit("DistantVillage", tint);
        List<Vector3> vertices = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        List<int> triangles = new List<int>();
        List<Vector3> towerVertices = new List<Vector3>();
        List<Vector2> towerUvs = new List<Vector2>();
        List<int> towerTriangles = new List<int>();
        float villageRadius = radius - 55f;
        int villageCount = 4;
        for (int village = 0; village < villageCount; village++)
        {
            float angle = village / (float)villageCount * Mathf.PI * 2f + 0.55f;
            Vector3 direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            Vector3 origin = center + direction * villageRadius;
            int houses = 4 + random.Next(4);
            for (int i = 0; i < houses; i++)
            {
                float spread = 34f;
                Vector3 position = origin + new Vector3(
                    (float)random.NextDouble() * spread - spread * 0.5f, baseHeight,
                    (float)random.NextDouble() * spread - spread * 0.5f);
                float width = TrackMeshBuilder.RandomRange(random, 5f, 9f);
                float depth = TrackMeshBuilder.RandomRange(random, 5f, 8f);
                float height = TrackMeshBuilder.RandomRange(random, 4.5f, 7.5f);
                Quaternion rotation = Quaternion.Euler(0f, (float)random.NextDouble() * 360f, 0f);
                TrackMeshBuilder.AddBox(vertices, uvs, triangles, position + Vector3.up * height * 0.5f, rotation,
                    new Vector3(width, height, depth));
                // A pitched roof: two slanted slabs read as a gable even at this distance.
                TrackMeshBuilder.AddBox(vertices, uvs, triangles, position + Vector3.up * (height + 1.1f), rotation,
                    new Vector3(width * 0.62f, 2.4f, depth * 1.05f));
            }
            if (village % 2 == 0)
            {
                Vector3 tower = origin + new Vector3(10f, baseHeight, 6f);
                TrackMeshBuilder.AddBox(towerVertices, towerUvs, towerTriangles, tower + Vector3.up * 7f,
                    Quaternion.identity, new Vector3(3.2f, 14f, 3.2f));
                TrackMeshBuilder.AddBox(towerVertices, towerUvs, towerTriangles, tower + Vector3.up * 15.2f,
                    Quaternion.identity, new Vector3(1.4f, 3.2f, 1.4f));
            }
            else
            {
                Vector3 mill = origin + new Vector3(-14f, baseHeight, -8f);
                TrackMeshBuilder.AddCylinder(vertices, uvs, triangles, mill + Vector3.up * 6f, 2.6f, 1.5f, 12f, 8, Quaternion.identity);
                TrackMeshBuilder.AddBox(towerVertices, towerUvs, towerTriangles, mill + new Vector3(0f, 12.5f, 0f),
                    Quaternion.Euler(0f, 0f, 24f), new Vector3(1.1f, 9f, 0.5f));
                TrackMeshBuilder.AddBox(towerVertices, towerUvs, towerTriangles, mill + new Vector3(0f, 12.5f, 0f),
                    Quaternion.Euler(0f, 0f, -24f), new Vector3(1.1f, 9f, 0.5f));
            }
        }
        Mesh villageHouses = TrackMeshBuilder.Create("DistantVillageHouses", vertices, uvs, new[] { triangles }, new[] { material });
        TrackMeshBuilder.CreateObject("DistantVillages", villageHouses, new[] { material }, parent, false, false);
        Mesh towers = TrackMeshBuilder.Create("DistantVillageTowers", towerVertices, towerUvs, new[] { towerTriangles }, new[] { material });
        TrackMeshBuilder.CreateObject("DistantVillageTowers", towers, new[] { material }, parent, false, false);
    }

    private static Material CreateRidgeMaterial(string name, Color ridge, Color fog, bool snow)
    {
        // The horizon uses its own fog-free shader: with the scene fog enabled these rings were
        // washed back to the fog colour long before their crests, which is exactly what made the
        // skyline look like a flat wall. The baked gradient now does the aerial perspective.
        Shader shader = Resources.Load<Shader>("Shaders/HorizonRidge");
        if (shader == null) shader = Shader.Find("RussoBalt/HorizonRidge");
        if (shader == null) return RaceMaterialFactory.CreateUnlit(name, ridge);
        Material material = new Material(shader) { name = name };
        material.SetTexture("_BaseMap", CreateHorizonGradient(name + "Gradient", ridge, fog, snow));
        material.SetColor("_BaseColor", Color.white);
        material.enableInstancing = true;
        return material;
    }

    private static Texture2D CreateHorizonGradient(string name, Color ridge, Color fog, bool snow)
    {
        const int height = 64;
        Texture2D texture = new Texture2D(2, height, TextureFormat.RGBA32, false)
        {
            name = name,
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        Color haze = Color.Lerp(fog, ridge, 0.2f);
        // Snow reads as a pale band on the last stretch below the crest, with a soft edge.
        Color snowColor = Color.Lerp(new Color(0.93f, 0.95f, 0.99f), fog, 0.18f);
        for (int y = 0; y < height; y++)
        {
            float t = y / (height - 1f);
            float blend = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.14f) / 0.66f));
            Color color = Color.Lerp(haze, ridge, blend);
            if (snow)
            {
                float snowBlend = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.82f) / 0.14f));
                color = Color.Lerp(color, snowColor, snowBlend * 0.82f);
            }
            for (int x = 0; x < 2; x++) texture.SetPixel(x, y, color);
        }
        texture.Apply();
        return texture;
    }

    private static void CreateDistantGround(Transform parent, Vector3 center, Material groundMaterial)
    {
        List<Vector3> vertices = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        List<int> triangles = new List<int>();
        float size = 4000f;
        float y = -6.2f;
        Vector3 a = center + new Vector3(-size, y, -size);
        Vector3 b = center + new Vector3(-size, y, size);
        Vector3 c = center + new Vector3(size, y, size);
        Vector3 d = center + new Vector3(size, y, -size);
        TrackMeshBuilder.AddQuad(vertices, uvs, triangles, a, b, c, d, -size * 0.05f, -size * 0.05f, size * 0.1f, size * 0.1f);
        Mesh mesh = TrackMeshBuilder.Create("DistantGround", vertices, uvs, new[] { triangles }, new[] { groundMaterial });
        TrackMeshBuilder.CreateObject("DistantGround", mesh, new[] { groundMaterial }, parent, false, false);
    }

    private static void CreateSea(Transform parent, TrackEnvironmentProfile profile, Vector3 center, Material seaMaterial, TrackBuilder builder)
    {
        // The water is a tiled sheet rather than one quad: every tile whose footprint comes near
        // the racing line is skipped, so the sea can never hang above the road on a low section of
        // a coastal lap. Tiles are 40 m across, which keeps the shoreline looking continuous.
        const float size = 2600f;
        const int cells = 64;
        float step = size * 2f / cells;
        float clearance = builder.track.roadWidth * 0.5f + profile.shoulderWidth + profile.roadCutBlend + step;
        List<Vector3> vertices = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        List<int> triangles = new List<int>();
        for (int z = 0; z < cells; z++)
        {
            for (int x = 0; x < cells; x++)
            {
                float x0 = center.x - size + x * step;
                float z0 = center.z - size + z * step;
                Vector3 cellCenter = new Vector3(x0 + step * 0.5f, profile.seaLevel, z0 + step * 0.5f);
                if (builder.RoadDistanceAt(cellCenter) < clearance) continue;
                Vector3 a = new Vector3(x0, profile.seaLevel, z0);
                Vector3 b = new Vector3(x0, profile.seaLevel, z0 + step);
                Vector3 c = new Vector3(x0 + step, profile.seaLevel, z0 + step);
                Vector3 d = new Vector3(x0 + step, profile.seaLevel, z0);
                TrackMeshBuilder.AddQuad(vertices, uvs, triangles, a, b, c, d, x0 * 0.05f, z0 * 0.05f, step * 0.05f, step * 0.05f);
            }
        }
        if (triangles.Count == 0) return;
        Mesh mesh = TrackMeshBuilder.Create("Sea", vertices, uvs, new[] { triangles }, new[] { seaMaterial });
        TrackMeshBuilder.CreateObject("Sea", mesh, new[] { seaMaterial }, parent, false, false);

    }

    private static void CreateHarbor(Transform parent, TrackEnvironmentProfile profile, IReadOnlyList<Vector3> samples, TrackTerrainBuilder terrain, System.Random random, Material stone, Material wood, Material sail, Material metal, Material lamp)
    {
        Vector3 southern = samples[0];
        for (int i = 1; i < samples.Count; i++)
            if (samples[i].z < southern.z) southern = samples[i];
        float harborZ = profile.coastlineZ - 4f;
        float harborX = southern.x;
        List<Vector3> vertices = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        List<int> masonry = new List<int>();
        List<int> timber = new List<int>();
        List<int> sails = new List<int>();
        List<int> metals = new List<int>();
        List<int> lamps = new List<int>();
        TrackMeshBuilder.AddBox(vertices, uvs, masonry, new Vector3(harborX, profile.seaLevel + 0.45f, harborZ + 8f), Quaternion.identity, new Vector3(105f, 1.2f, 16f));
        TrackMeshBuilder.AddBox(vertices, uvs, masonry, new Vector3(harborX - 38f, profile.seaLevel + 0.25f, harborZ - 34f), Quaternion.identity, new Vector3(12f, 1.4f, 72f));
        TrackMeshBuilder.AddBox(vertices, uvs, masonry, new Vector3(harborX + 38f, profile.seaLevel + 0.25f, harborZ - 34f), Quaternion.identity, new Vector3(12f, 1.4f, 72f));
        for (int i = 0; i < 5; i++)
        {
            float x = harborX - 30f + i * 15f;
            TrackMeshBuilder.AddBox(vertices, uvs, timber, new Vector3(x, profile.seaLevel + 0.85f, harborZ - 18f), Quaternion.identity, new Vector3(2.2f, 0.35f, 32f));
            TrackMeshBuilder.AddCylinder(vertices, uvs, metals, new Vector3(x, profile.seaLevel + 1.1f, harborZ - 5f), 0.18f, 0.18f, 1.1f, 8, Quaternion.identity);
            if (i % 2 == 0)
            {
                float boatZ = harborZ - 28f - random.Next(0, 8);
                Quaternion rotation = Quaternion.Euler(0f, random.Next(-25, 25), 0f);
                TrackMeshBuilder.AddBox(vertices, uvs, timber, new Vector3(x + 4f, profile.seaLevel + 0.45f, boatZ), rotation, new Vector3(2.6f, 0.65f, 6.5f));
                TrackMeshBuilder.AddCylinder(vertices, uvs, metals, new Vector3(x + 4f, profile.seaLevel + 3.7f, boatZ), 0.07f, 0.05f, 6.5f, 6, Quaternion.identity);
                TrackMeshBuilder.AddTriangle(vertices, uvs, sails, new Vector3(x + 4f, profile.seaLevel + 6.5f, boatZ), new Vector3(x + 4f, profile.seaLevel + 1.6f, boatZ), new Vector3(x + 4f, profile.seaLevel + 1.6f, boatZ + 3.2f));
            }
        }
        Vector3 lighthousePosition = new Vector3(harborX + 38f, profile.seaLevel + 0.9f, harborZ - 68f);
        TrackMeshBuilder.AddCylinder(vertices, uvs, masonry, lighthousePosition + Vector3.up * 5f, 2.2f, 1.5f, 10f, 12, Quaternion.identity);
        TrackMeshBuilder.AddCylinder(vertices, uvs, metals, lighthousePosition + Vector3.up * 10.6f, 1.7f, 1.7f, 1.3f, 12, Quaternion.identity);
        TrackMeshBuilder.AddCylinder(vertices, uvs, lamps, lighthousePosition + Vector3.up * 10.7f, 1.25f, 1.25f, 0.9f, 12, Quaternion.identity);
        Mesh mesh = TrackMeshBuilder.Create("Harbor", vertices, uvs, new[] { masonry, timber, sails, metals, lamps }, new[] { stone, wood, sail, metal, lamp });
        TrackMeshBuilder.CreateObject("Harbor", mesh, new[] { stone, wood, sail, metal, lamp }, parent, true, true);
    }

    public static void BuildSections(Transform parent, TrackEnvironmentProfile profile, TrackBuilder builder, TrackTerrainBuilder terrain, System.Random random, Material bannerMaterial, Material metalMaterial, Material woodMaterial, Material stoneMaterial, Material warmStoneMaterial, Material roofMaterial, Material glassMaterial)
    {
        TrackData.TrackSection[] sections = builder.EffectiveSections;
        foreach (TrackData.TrackSection section in sections)
        {
            if (section == null) continue;
            float start = Mathf.Repeat(section.startProgress, 1f) * builder.TrackLength;
            if (builder.IsStartSafeZone(builder.PointAtDistance(start))) continue;
            switch (section.kind)
            {
                case TrackData.TrackSectionKind.Chikane:
                    CreateChikaneSection(parent, profile, builder, section, start, metalMaterial, bannerMaterial);
                    break;
                case TrackData.TrackSectionKind.StoneBridge:
                    CreateStoneBridge(parent, profile, builder, terrain, section, start, stoneMaterial);
                    break;
                case TrackData.TrackSectionKind.StoneSection:
                    CreateStoneSection(parent, builder, section, start, stoneMaterial);
                    break;
                case TrackData.TrackSectionKind.RangerStation:
                    CreateRangerStation(parent, builder, terrain, section, start, random, stoneMaterial, warmStoneMaterial, roofMaterial, glassMaterial);
                    break;
                case TrackData.TrackSectionKind.Grandstand:
                    CreateGrandstand(parent, builder, terrain, section, start, woodMaterial);
                    break;
            }
        }
    }

    private static void CreateChikaneSection(Transform parent, TrackEnvironmentProfile profile, TrackBuilder builder, TrackData.TrackSection section, float start, Material metalMaterial, Material bannerMaterial)
    {
        float half = builder.track.roadWidth * 0.5f;
        float length = Mathf.Clamp(section.lengthMeters, 36f, Mathf.Min(120f, builder.TrackLength * 0.25f));
        float amplitude = Mathf.Clamp(section.amplitudeMeters, 0.5f, Mathf.Min(2.2f, half + profile.shoulderWidth - 0.75f));
        List<Vector3> vertices = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        List<int> rails = new List<int>();
        List<int> markers = new List<int>();
        float step = 3.5f;
        float previousDistance = start;
        for (float distance = start; distance <= start + length + step; distance += step)
        {
            float currentDistance = Mathf.Min(distance, start + length);
            float t = Mathf.Clamp01((currentDistance - start) / length);
            float envelope = SmoothStep(0f, 0.12f, t) * (1f - SmoothStep(0.88f, 1f, t));
            float wave = Mathf.Sin(t * Mathf.PI * 4f) * envelope;
            builder.FrameAtDistance(currentDistance, out Vector3 point, out Vector3 tangent, out Vector3 right, out Vector3 normal);
            float roadOffset = builder.RoadHeightOffsetAtDistance(currentDistance);
            if (distance > start)
            {
                builder.FrameAtDistance(previousDistance, out Vector3 previousPoint, out _, out Vector3 previousRight, out Vector3 previousNormal);
                float previousT = Mathf.Clamp01((previousDistance - start) / length);
                float previousEnvelope = SmoothStep(0f, 0.12f, previousT) * (1f - SmoothStep(0.88f, 1f, previousT));
                float previousWave = Mathf.Sin(previousT * Mathf.PI * 4f) * previousEnvelope;
                float previousOffset = builder.RoadHeightOffsetAtDistance(previousDistance);
                for (int side = -1; side <= 1; side += 2)
                {
                    float inset = amplitude * (0.5f + side * wave * 0.5f);
                    float previousInset = amplitude * (0.5f + side * previousWave * 0.5f);
                    float lateral = side * (half + profile.shoulderWidth + 0.35f - inset);
                    float previousLateral = side * (half + profile.shoulderWidth + 0.35f - previousInset);
                    for (int height = 0; height < 2; height++)
                    {
                        float y = 0.5f + height * 0.48f;
                        TrackMeshBuilder.AddBeam(vertices, uvs, rails,
                            previousPoint + previousRight * previousLateral + previousNormal * (previousOffset + y),
                            point + right * lateral + normal * (roadOffset + y), 0.11f, 0.12f, normal);
                    }
                }
            }
            if (Mathf.RoundToInt((currentDistance - start) / step) % 2 == 0)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    float inset = amplitude * (0.5f + side * wave * 0.5f);
                    float lateral = side * (half + profile.shoulderWidth + 0.35f - inset);
                    TrackMeshBuilder.AddBox(vertices, uvs, rails, point + right * lateral + normal * (roadOffset + 0.48f),
                        Quaternion.LookRotation(tangent, normal), new Vector3(0.14f, 1.08f, 0.14f));
                }
            }
            previousDistance = currentDistance;
            if (currentDistance >= start + length) break;
        }
        for (float distance = start + 3f; distance < start + length; distance += 11f)
        {
            builder.FrameAtDistance(distance, out Vector3 point, out Vector3 tangent, out Vector3 right, out Vector3 normal);
            float offset = builder.RoadHeightOffsetAtDistance(distance);
            TrackMeshBuilder.AddBox(vertices, uvs, markers, point + right * (half + 0.25f) + normal * (offset + 0.72f),
                Quaternion.LookRotation(tangent, normal), new Vector3(0.08f, 0.34f, 1.1f));
        }
        Mesh mesh = TrackMeshBuilder.Create("TrackSection_" + section.id, vertices, uvs, new[] { rails, markers }, new[] { metalMaterial, bannerMaterial });
        TrackMeshBuilder.CreateObject("TrackSection_" + section.id, mesh, new[] { metalMaterial, bannerMaterial }, parent, true, true);
    }

    private static void CreateStoneBridge(Transform parent, TrackEnvironmentProfile profile, TrackBuilder builder, TrackTerrainBuilder terrain, TrackData.TrackSection section, float start, Material stoneMaterial)
    {
        float half = builder.track.roadWidth * 0.5f;
        float shoulder = profile.shoulderWidth;
        float length = Mathf.Clamp(section.lengthMeters, 24f, Mathf.Min(72f, builder.TrackLength * 0.2f));
        List<Vector3> vertices = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        List<int> triangles = new List<int>();
        float step = 2.5f;
        for (float distance = start; distance < start + length; distance += step)
        {
            float current = Mathf.Min(distance + step, start + length);
            float segmentLength = current - distance;
            float middle = (distance + current) * 0.5f;
            builder.FrameAtDistance(middle, out Vector3 point, out Vector3 tangent, out Vector3 right, out Vector3 normal);
            float offset = builder.RoadHeightOffsetAtDistance(middle);
            Quaternion rotation = Quaternion.LookRotation(tangent, normal);
            TrackMeshBuilder.AddBox(vertices, uvs, triangles, point + normal * (offset - 0.14f), rotation,
                new Vector3(builder.track.roadWidth + shoulder * 2f + 0.8f, 0.28f, segmentLength + 0.06f));
            for (int side = -1; side <= 1; side += 2)
            {
                float lateral = side * (half + shoulder + 0.5f);
                TrackMeshBuilder.AddBox(vertices, uvs, triangles, point + right * lateral + normal * (offset + 0.36f), rotation,
                    new Vector3(0.4f, 0.82f, segmentLength + 0.04f));
            }
        }
        int archCount = Mathf.Max(2, Mathf.RoundToInt(length / 15f));
        float archSpan = length / archCount;
        for (int arch = 0; arch < archCount; arch++)
        {
            float archCenter = start + archSpan * (arch + 0.5f);
            Vector3 previous = Vector3.zero;
            for (int i = 0; i <= 10; i++)
            {
                float t = i / 10f;
                float distance = archCenter - archSpan * 0.46f + archSpan * 0.92f * t;
                builder.FrameAtDistance(distance, out Vector3 point, out Vector3 tangent, out Vector3 right, out Vector3 normal);
                float deckOffset = builder.RoadHeightOffsetAtDistance(distance) - 0.34f;
                float archOffset = deckOffset - (0.9f + Mathf.Sin(t * Mathf.PI) * 2.3f);
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 current = point + right * side * (half + shoulder * 0.55f) + normal * archOffset;
                    if (i > 0)
                    {
                        Vector3 previousSide = previous + right * side * (half + shoulder * 0.55f);
                        TrackMeshBuilder.AddBeam(vertices, uvs, triangles, previousSide, current, 0.52f, 0.46f, normal);
                    }
                    if (i % 2 == 0)
                    {
                        Vector3 top = point + right * side * (half + shoulder * 0.55f) + normal * deckOffset;
                        TrackMeshBuilder.AddBox(vertices, uvs, triangles, (current + top) * 0.5f, Quaternion.LookRotation(tangent, normal),
                            new Vector3(0.42f, Mathf.Max(0.2f, Vector3.Dot(top - current, normal)), 0.42f));
                    }
                }
                previous = point;
            }
        }
        for (float distance = start; distance <= start + length; distance += length)
        {
            builder.FrameAtDistance(distance, out Vector3 point, out Vector3 tangent, out Vector3 right, out Vector3 normal);
            float roadOffset = builder.RoadHeightOffsetAtDistance(distance);
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 position = point + right * side * (half + shoulder + 0.5f);
                float bottom = Mathf.Min(terrain.SampleHeight(position), point.y - 0.5f);
                TrackMeshBuilder.AddBox(vertices, uvs, triangles, new Vector3(position.x, (bottom + point.y + roadOffset + 0.75f) * 0.5f, position.z),
                    Quaternion.LookRotation(tangent, Vector3.up), new Vector3(0.85f, point.y + roadOffset + 0.75f - bottom, 1.1f));
            }
        }
        Mesh mesh = TrackMeshBuilder.Create("TrackSection_" + section.id, vertices, uvs, new[] { triangles }, new[] { stoneMaterial });
        TrackMeshBuilder.CreateObject("TrackSection_" + section.id, mesh, new[] { stoneMaterial }, parent, true, true);
    }

    private static void CreateStoneSection(Transform parent, TrackBuilder builder, TrackData.TrackSection section, float start, Material stoneMaterial)
    {
        float half = builder.track.roadWidth * 0.5f;
        float length = Mathf.Clamp(section.lengthMeters, 24f, Mathf.Min(110f, builder.TrackLength * 0.25f));
        List<Vector3> vertices = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        List<int> triangles = new List<int>();
        for (float distance = start; distance < start + length; distance += 3f)
        {
            float current = Mathf.Min(distance + 3f, start + length);
            float middle = (distance + current) * 0.5f;
            builder.FrameAtDistance(middle, out Vector3 point, out Vector3 tangent, out Vector3 right, out Vector3 normal);
            float offset = builder.RoadHeightOffsetAtDistance(middle);
            Quaternion rotation = Quaternion.LookRotation(tangent, normal);
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 lateral = right * side * (half + 1.55f);
                TrackMeshBuilder.AddBox(vertices, uvs, triangles, point + lateral + normal * (offset + 0.22f), rotation,
                    new Vector3(0.42f, 0.54f, current - distance + 0.03f));
                if (Mathf.RoundToInt((distance - start) / 3f) % 2 == 0)
                    TrackMeshBuilder.AddBox(vertices, uvs, triangles, point + lateral + normal * (offset + 0.62f), rotation,
                        new Vector3(0.56f, 0.18f, 0.56f));
            }
        }
        Mesh mesh = TrackMeshBuilder.Create("TrackSection_" + section.id, vertices, uvs, new[] { triangles }, new[] { stoneMaterial });
        TrackMeshBuilder.CreateObject("TrackSection_" + section.id, mesh, new[] { stoneMaterial }, parent, true, true);
    }

    private static void CreateRangerStation(Transform parent, TrackBuilder builder, TrackTerrainBuilder terrain, TrackData.TrackSection section, float start, System.Random random, Material stoneMaterial, Material warmStoneMaterial, Material roofMaterial, Material glassMaterial)
    {
        builder.FrameAtDistance(start, out Vector3 point, out Vector3 tangent, out Vector3 right, out Vector3 normal);
        float side = section.side < 0f ? -1f : 1f;
        Vector3 position = point + right * side * (builder.track.roadWidth * 0.5f + 16f);
        position.y = terrain.SampleHeight(position);
        GameObject root = new GameObject("TrackSection_" + section.id);
        root.transform.SetParent(parent, false);
        GameObject prefab = Resources.Load<GameObject>("Environment/ReleaseKit/Building_Log_Cabin_Detailed_01");
        GameObject building;
        if (prefab != null)
        {
            building = InstantiateAsset(prefab, position, Quaternion.LookRotation(-right * side, Vector3.up), root.transform);
            building.transform.localScale = Vector3.one * 1.15f;
            GroundInstance(building, terrain);
        }
        else building = CreateFallbackBuilding(root.transform, position, Quaternion.LookRotation(-right * side, Vector3.up), random, false, stoneMaterial, warmStoneMaterial, roofMaterial, glassMaterial);
        building.name = "RangerStation";
        SetStatic(building);
        if (!HasRoadClearance(building, builder, true))
        {
            if (Application.isPlaying) Object.Destroy(root);
            else Object.DestroyImmediate(root);
        }
    }

    private static void CreateGrandstand(Transform parent, TrackBuilder builder, TrackTerrainBuilder terrain, TrackData.TrackSection section, float start, Material woodMaterial)
    {
        builder.FrameAtDistance(start, out Vector3 point, out Vector3 tangent, out Vector3 right, out Vector3 normal);
        float side = section.side < 0f ? -1f : 1f;
        Vector3 position = point + right * side * (builder.track.roadWidth * 0.5f + 14f);
        position.y = terrain.SampleHeight(position);
        Quaternion rotation = Quaternion.LookRotation(-right * side, Vector3.up);
        Vector3 away = rotation * Vector3.back;
        List<Vector3> vertices = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        List<int> triangles = new List<int>();
        for (int row = 0; row < 4; row++)
        {
            Vector3 center = position + away * (0.8f + row * 1.05f) + Vector3.up * (0.35f + row * 0.62f);
            TrackMeshBuilder.AddBox(vertices, uvs, triangles, center, rotation, new Vector3(18f, 0.42f, 1.35f));
        }
        for (float x = -8f; x <= 8f; x += 4f)
        {
            Vector3 post = position + rotation * new Vector3(x, 2.15f, 0f) + away * 2.4f;
            TrackMeshBuilder.AddBox(vertices, uvs, triangles, post, rotation, new Vector3(0.18f, 4.3f, 0.18f));
        }
        TrackMeshBuilder.AddBox(vertices, uvs, triangles, position + away * 2.1f + Vector3.up * 4.45f, rotation, new Vector3(19f, 0.18f, 6f));
        Mesh mesh = TrackMeshBuilder.Create("TrackSection_" + section.id, vertices, uvs, new[] { triangles }, new[] { woodMaterial });
        TrackMeshBuilder.CreateObject("TrackSection_" + section.id, mesh, new[] { woodMaterial }, parent, true, true);
    }

    private static float SmoothStep(float edge0, float edge1, float value)
    {
        float t = Mathf.Clamp01((value - edge0) / Mathf.Max(0.0001f, edge1 - edge0));
        return t * t * (3f - 2f * t);
    }

    public static void GroundInstance(GameObject instance, TrackTerrainBuilder terrain, float embed = 0.02f)
    {
        if (instance == null || terrain == null) return;
        List<Vector3> supportPoints = new List<Vector3>();
        MeshRenderer[] renderers = instance.GetComponentsInChildren<MeshRenderer>(true);
        int bestPriority = int.MaxValue;
        foreach (MeshRenderer renderer in renderers)
        {
            if (renderer == null) continue;
            int priority = SupportPriority(renderer.name);
            if (priority < 0) continue;
            if (priority < bestPriority)
            {
                bestPriority = priority;
                supportPoints.Clear();
            }
            if (priority == bestPriority) AppendRendererSupportPoints(renderer, supportPoints);
        }
        if (supportPoints.Count == 0) AppendRootFootprint(instance, renderers, supportPoints);
        if (supportPoints.Count == 0) return;

        float lift = float.PositiveInfinity;
        foreach (Vector3 point in supportPoints)
        {
            if (!terrain.TrySampleHeight(point, out float groundHeight, out _)) continue;
            lift = Mathf.Min(lift, groundHeight + embed - point.y);
        }
        if (float.IsNaN(lift) || float.IsInfinity(lift)) return;
        // Translation only: trees remain vertical and imported/yaw rotations are preserved.
        instance.transform.position += Vector3.up * lift;

        // Safety net: if the model still hangs above the terrain (support detection missed its base), drop it down.
        Bounds worldBounds = GetBounds(instance);
        Vector3 probe = new Vector3(worldBounds.center.x, worldBounds.min.y, worldBounds.center.z);
        if (!terrain.TrySampleHeight(probe, out float probeGround, out _)) return;
        float gap = worldBounds.min.y - (probeGround + embed);
        if (gap > 0.25f) instance.transform.position += Vector3.down * gap;
    }

    private static int SupportPriority(string rendererName)
    {
        string value = rendererName.ToLowerInvariant();
        bool vineyard = value.Contains("vineyard");
        if (value.Contains("foundation") || value.Contains("base") || value.Contains("road")
            || (vineyard && value.Contains("terrace")) || value.Contains("cliff_mass")) return 0;
        if (value.Contains("trunk") || value.Contains("pier") || value.StartsWith("grandstand_post")
            || value.Contains("post") || value.Contains("wheel") || value.Contains("stem") || value.Contains("pillar")) return 1;
        if (value.Contains("telegraph") && value.Contains("pole")) return 2;
        // Decks are considered only when the asset has no lower foundation/piers.
        if (value.Contains("deck")) return 3;
        return -1;
    }

    private static void AppendRendererSupportPoints(MeshRenderer renderer, List<Vector3> points)
    {
        MeshFilter filter = renderer.GetComponent<MeshFilter>();
        Mesh mesh = filter != null ? filter.sharedMesh : null;
        if (mesh == null) return;
        Bounds bounds = mesh.bounds;
        if (mesh.isReadable)
        {
            Vector3[] vertices = mesh.vertices;
            float bottom = bounds.min.y;
            float band = Mathf.Max(0.035f, bounds.size.y * 0.06f);
            int count = 0;
            Vector3 minimum = Vector3.zero;
            Vector3 maximum = Vector3.zero;
            Vector3 lowest = Vector3.zero;
            bool footprintInitialized = false;
            float lowestY = float.PositiveInfinity;
            for (int i = 0; i < vertices.Length; i++)
            {
                if (vertices[i].y > bottom + band) continue;
                count++;
                if (!footprintInitialized)
                {
                    minimum = vertices[i];
                    maximum = vertices[i];
                    footprintInitialized = true;
                }
                if (vertices[i].y < lowestY)
                {
                    lowestY = vertices[i].y;
                    lowest = vertices[i];
                }
                if (vertices[i].x < minimum.x) minimum.x = vertices[i].x;
                if (vertices[i].x > maximum.x) maximum.x = vertices[i].x;
                if (vertices[i].z < minimum.z) minimum.z = vertices[i].z;
                if (vertices[i].z > maximum.z) maximum.z = vertices[i].z;
            }
            if (count > 0)
            {
                minimum.y = lowestY;
                maximum.y = lowestY;
                points.Add(renderer.transform.TransformPoint(lowest));
                points.Add(renderer.transform.TransformPoint(minimum));
                points.Add(renderer.transform.TransformPoint(maximum));
                int stride = Mathf.Max(1, count / 64);
                int added = 0;
                int visited = 0;
                for (int i = 0; i < vertices.Length && added < 64; i++)
                {
                    if (vertices[i].y > bottom + band) continue;
                    if (visited % stride == 0)
                    {
                        points.Add(renderer.transform.TransformPoint(vertices[i]));
                        added++;
                    }
                    visited++;
                }
                return;
            }
        }
        float x = bounds.min.x;
        float z = bounds.min.z;
        float right = bounds.max.x;
        float back = bounds.max.z;
        float y = bounds.min.y;
        points.Add(renderer.transform.TransformPoint(new Vector3(x, y, z)));
        points.Add(renderer.transform.TransformPoint(new Vector3(right, y, z)));
        points.Add(renderer.transform.TransformPoint(new Vector3(x, y, back)));
        points.Add(renderer.transform.TransformPoint(new Vector3(right, y, back)));
        points.Add(renderer.transform.TransformPoint(new Vector3(bounds.center.x, y, bounds.center.z)));
    }

    private static void AppendRootFootprint(GameObject instance, MeshRenderer[] renderers, List<Vector3> points)
    {
        Bounds worldBounds = new Bounds();
        bool initialized = false;
        foreach (MeshRenderer renderer in renderers)
        {
            if (renderer == null) continue;
            if (!initialized)
            {
                worldBounds = renderer.bounds;
                initialized = true;
            }
            else worldBounds.Encapsulate(renderer.bounds);
        }
        if (!initialized) return;
        bool tree = instance.name.StartsWith("Tree_", System.StringComparison.OrdinalIgnoreCase);
        float cap = tree ? 0.8f : instance.name.StartsWith("Building_", System.StringComparison.OrdinalIgnoreCase) ? 4f : 2.5f;
        float halfX = Mathf.Min(cap, worldBounds.extents.x);
        float halfZ = Mathf.Min(cap, worldBounds.extents.z);
        Vector3 center = new Vector3(worldBounds.center.x, worldBounds.min.y, worldBounds.center.z);
        for (int z = -1; z <= 1; z++)
            for (int x = -1; x <= 1; x++)
                points.Add(center + new Vector3(x * halfX, 0f, z * halfZ));
    }

    public static Bounds GetBounds(GameObject instance)
    {
        MeshRenderer[] renderers = instance.GetComponentsInChildren<MeshRenderer>();
        if (renderers.Length == 0) return new Bounds(instance.transform.position, Vector3.zero);
        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
        return bounds;
    }

    public static GameObject InstantiateAsset(GameObject prefab, Vector3 position, Quaternion rotation, Transform parent)
    {
        if (prefab == null)
            return null;
        GameObject instance = Object.Instantiate(prefab, position, rotation * prefab.transform.rotation, parent);
        ConfigureRuntimeLODs(instance, prefab.name);
        return instance;
    }

    private static void ConfigureRuntimeLODs(GameObject instance, string assetName)
    {
        if (!lodSourceCache.TryGetValue(assetName, out GameObject[] sources))
        {
            sources = new[]
            {
                Resources.Load<GameObject>($"Environment/ReleaseKit/{assetName}_LOD1"),
                Resources.Load<GameObject>($"Environment/ReleaseKit/{assetName}_LOD2")
            };
            lodSourceCache[assetName] = sources;
        }
        GameObject lod1Source = sources[0];
        GameObject lod2Source = sources[1];
        if (lod1Source == null && lod2Source == null)
            return;
        List<LOD> lods = new List<LOD>
        {
            new LOD(0.35f, instance.GetComponentsInChildren<MeshRenderer>(true))
        };
        if (lod1Source != null)
        {
            GameObject lod1 = Object.Instantiate(lod1Source, instance.transform, false);
            lod1.name = assetName + "_LOD1";
            lod1.transform.localPosition = Vector3.zero;
            lod1.transform.localRotation = Quaternion.identity;
            lod1.transform.localScale = Vector3.one;
            lods.Add(new LOD(0.12f, lod1.GetComponentsInChildren<MeshRenderer>(true)));
        }
        if (lod2Source != null)
        {
            GameObject lod2 = Object.Instantiate(lod2Source, instance.transform, false);
            lod2.name = assetName + "_LOD2";
            lod2.transform.localPosition = Vector3.zero;
            lod2.transform.localRotation = Quaternion.identity;
            lod2.transform.localScale = Vector3.one;
            lods.Add(new LOD(0.035f, lod2.GetComponentsInChildren<MeshRenderer>(true)));
        }
        LODGroup group = instance.AddComponent<LODGroup>();
        group.SetLODs(lods.ToArray());
        group.fadeMode = LODFadeMode.CrossFade;
    }

    public static void SetStatic(GameObject instance, bool addCollider = true)
    {
        if (instance == null) return;
        foreach (Collider collider in instance.GetComponentsInChildren<Collider>(true)) DestroyCollider(collider);
        foreach (Transform child in instance.GetComponentsInChildren<Transform>(true)) child.gameObject.isStatic = true;
        if (!addCollider) return;

        MeshRenderer[] collisionRenderers = GetCollisionRenderers(instance);
        List<MeshRenderer> solid = new List<MeshRenderer>();
        List<MeshRenderer> archLeft = new List<MeshRenderer>();
        List<MeshRenderer> archRight = new List<MeshRenderer>();
        foreach (MeshRenderer renderer in collisionRenderers)
        {
            if (renderer == null || !IsSolidDecorName(renderer.name)) continue;
            MeshFilter filter = renderer.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null) continue;
            solid.Add(renderer);
            if (!IsStartArchName(renderer.name)) continue;
            Vector3 localCenter = instance.transform.InverseTransformPoint(renderer.transform.TransformPoint(filter.sharedMesh.bounds.center));
            (localCenter.x < 0f ? archLeft : archRight).Add(renderer);
        }
        if (archLeft.Count > 0 || archRight.Count > 0)
        {
            // Two pillar proxies keep the start/arch roadway open.
            AddBoundsCollider(instance, archLeft);
            AddBoundsCollider(instance, archRight);
        }
        else AddBoundsCollider(instance, solid);
    }

    internal static MeshRenderer[] GetCollisionRenderers(GameObject instance)
    {
        if (instance == null) return System.Array.Empty<MeshRenderer>();
        LODGroup lodGroup = instance.GetComponentInChildren<LODGroup>(true);
        if (lodGroup == null) return instance.GetComponentsInChildren<MeshRenderer>(true);
        LOD[] lods = lodGroup.GetLODs();
        if (lods.Length == 0 || lods[0].renderers == null) return System.Array.Empty<MeshRenderer>();
        List<MeshRenderer> result = new List<MeshRenderer>();
        foreach (Renderer renderer in lods[0].renderers)
            if (renderer is MeshRenderer meshRenderer) result.Add(meshRenderer);
        return result.ToArray();
    }

    internal static bool AddBoundsCollider(GameObject target, IEnumerable<MeshRenderer> renderers)
    {
        if (target == null) return false;
        Bounds localBounds = new Bounds();
        bool initialized = false;
        Matrix4x4 worldToLocal = target.transform.worldToLocalMatrix;
        foreach (MeshRenderer renderer in renderers)
        {
            MeshFilter filter = renderer != null ? renderer.GetComponent<MeshFilter>() : null;
            if (filter == null || filter.sharedMesh == null) continue;
            // Transform mesh corners directly; converting a yawed world AABB oversizes the proxy.
            Matrix4x4 meshToLocal = worldToLocal * renderer.transform.localToWorldMatrix;
            Bounds meshBounds = filter.sharedMesh.bounds;
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 local = meshToLocal.MultiplyPoint3x4(meshBounds.center + Vector3.Scale(meshBounds.extents, new Vector3(
                    (corner & 1) == 0 ? -1f : 1f,
                    (corner & 2) == 0 ? -1f : 1f,
                    (corner & 4) == 0 ? -1f : 1f)));
                if (!initialized)
                {
                    localBounds = new Bounds(local, Vector3.zero);
                    initialized = true;
                }
                else localBounds.Encapsulate(local);
            }
        }
        if (!initialized || float.IsNaN(localBounds.size.sqrMagnitude) || float.IsInfinity(localBounds.size.sqrMagnitude)) return false;
        BoxCollider collider = target.AddComponent<BoxCollider>();
        collider.center = localBounds.center;
        collider.size = Vector3.Max(localBounds.size, new Vector3(0.02f, 0.02f, 0.02f));
        return true;
    }

    private static bool IsStartArchName(string name)
    {
        string value = name.ToLowerInvariant();
        return value.Contains("start_arch") || value.Contains("startarch");
    }

    private static void DestroyCollider(Collider collider)
    {
        if (collider == null) return;
        if (Application.isPlaying) Object.Destroy(collider);
        else Object.DestroyImmediate(collider);
    }

    private static bool IsSolidDecorName(string name)
    {
        string value = name.ToLowerInvariant();
        if (value.Contains("wire") || value.Contains("cloud") || value.Contains("crown") || value.Contains("canopy")
            || value.Contains("leaf") || value.Contains("leaves") || value.Contains("needle") || value.Contains("bough")
            || value.Contains("snow") || value.Contains("banner") || value.Contains("checker") || value.Contains("pennant")
            || value.Contains("label") || value.Contains("flag") || value.Contains("insulator")) return false;
        bool tree = value.Contains("tree_");
        bool arch = value.Contains("start_arch") || value.Contains("startarch");
        bool telegraph = value.Contains("telegraph");
        if (arch) return value.Contains("pillar");
        if (telegraph) return value.Contains("pole") || value.Contains("crossarm");
        if (tree) return value.Contains("trunk") || value.Contains("branch") || value.Contains("limb") || value.Contains("bark");
        return true;
    }

    public static bool HasRoadClearance(GameObject instance, TrackBuilder builder, bool includeVisualBounds)
    {
        List<Bounds> bounds = new List<Bounds>();
        if (includeVisualBounds)
        {
            foreach (MeshRenderer renderer in instance.GetComponentsInChildren<MeshRenderer>(true))
            {
                string name = renderer.name.ToLowerInvariant();
                if (name.Contains("_lod1") || name.Contains("_lod2")) continue;
                bounds.Add(renderer.bounds);
            }
        }
        else
        {
            // Clearance follows the original solid LOD0 pieces, not the larger compound proxy.
            foreach (MeshRenderer renderer in GetCollisionRenderers(instance))
            {
                if (renderer == null || !IsSolidDecorName(renderer.name)) continue;
                MeshFilter filter = renderer.GetComponent<MeshFilter>();
                if (filter != null && filter.sharedMesh != null) bounds.Add(renderer.bounds);
            }
        }
        foreach (Bounds candidate in bounds)
        {
            float radius = new Vector2(candidate.extents.x, candidate.extents.z).magnitude;
            if (!builder.HasRoadClearance(candidate.center, radius)) return false;
        }
        return true;
    }

    private static void RegisterTreeCulling(GameObject tree)
    {
        if (tree == null) return;
        int index = cullableTrees.Count;
        cullableTrees.Add(new CullableTree
        {
            root = tree,
            lodGroup = tree.GetComponent<LODGroup>(),
            renderers = tree.GetComponentsInChildren<MeshRenderer>(true),
            visible = true,
            initialized = false,
            staggerMeters = ((index * 37) % 11 - 5) * 1.8f
        });
    }

    public static void UpdateTreeCulling(Vector3 focus, float maximumDistance)
    {
        for (int i = cullableTrees.Count - 1; i >= 0; i--)
        {
            CullableTree tree = cullableTrees[i];
            if (tree.root == null)
            {
                cullableTrees.RemoveAt(i);
                continue;
            }
            float distanceSquared = (tree.root.transform.position - focus).sqrMagnitude;
            float threshold = Mathf.Max(1f, maximumDistance + tree.staggerMeters);
            float enterSquared = Mathf.Max(1f, threshold - 9f) * Mathf.Max(1f, threshold - 9f);
            float exitSquared = (threshold + 9f) * (threshold + 9f);
            if (!tree.initialized)
            {
                tree.visible = distanceSquared <= exitSquared;
                tree.initialized = true;
            }
            else if (tree.visible && distanceSquared > exitSquared) tree.visible = false;
            else if (!tree.visible && distanceSquared < enterSquared) tree.visible = true;
            else continue;
            SetTreeVisible(tree, tree.visible);
        }
    }

    private static void SetTreeVisible(CullableTree tree, bool visible)
    {
        if (tree.lodGroup != null)
        {
            if (tree.lodGroup.enabled != visible) tree.lodGroup.enabled = visible;
            return;
        }
        foreach (MeshRenderer renderer in tree.renderers)
            if (renderer != null && renderer.enabled != visible) renderer.enabled = visible;
    }

    public static void ClearCulling() => cullableTrees.Clear();
}
