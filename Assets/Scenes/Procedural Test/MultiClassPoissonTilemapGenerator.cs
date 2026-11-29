using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// Dyskretna, kafelkowa implementacja Multi-Class Poisson Disk Sampling.
/// 
/// Każdy wygenerowany punkt jest anchor'em całej struktury.
/// Struktura jest pobierana z prefaba:
/// Grid
/// └── Tilemap
///
/// Wszystkie tile'e z prefaba są kopiowane do Output Tilemap.
/// Środek struktury jest ustawiany na wygenerowanym punkcie.
/// 
/// Każda para typów może mieć własną minimalną odległość.
/// Oprócz tego struktury nie mogą fizycznie nachodzić na siebie.
/// </summary>
public sealed class MultiClassPoissonTilemapGenerator : MonoBehaviour
{
    [Serializable]
    public sealed class PointTypeDefinition
    {
        [Tooltip("Unikalny identyfikator typu, np. A, B, C.")]
        public string id = "A";

        [Tooltip(
            "Prefab struktury. Prefab powinien mieć strukturę:\n" +
            "Grid\n" +
            "└── Tilemap"
        )]
        public GameObject structurePrefab;

        [Min(0)]
        [Tooltip("Ile struktur tego typu generator spróbuje umieścić.")]
        public int targetCount = 40;

        [Min(0f)]
        [Tooltip(
            "Minimalna odległość pomiędzy punktami centralnymi " +
            "struktur tego samego typu."
        )]
        public float minimumSameTypeDistance = 15f;
    }

    [Serializable]
    public sealed class PairDistanceRule
    {
        [Tooltip("Identyfikator pierwszego typu.")]
        public string firstTypeId = "A";

        [Tooltip("Identyfikator drugiego typu.")]
        public string secondTypeId = "B";

        [Min(0f)]
        [Tooltip(
            "Minimalna odległość pomiędzy punktami centralnymi " +
            "tych dwóch typów."
        )]
        public float minimumDistance = 10f;
    }

    [Serializable]
    public struct GeneratedPoint
    {
        public string typeId;

        [Tooltip("Punkt centralny / anchor wygenerowanej struktury.")]
        public Vector2Int cell;

        [HideInInspector]
        public int typeIndex;

        public GeneratedPoint(
            string typeId,
            int typeIndex,
            Vector2Int cell)
        {
            this.typeId = typeId;
            this.typeIndex = typeIndex;
            this.cell = cell;
        }
    }

    /// <summary>
    /// Wewnętrzne dane struktury odczytane z Tilemapy prefaba.
    /// </summary>
    private sealed class StructureTemplate
    {
        public GameObject prefab;

        public Vector2Int[] localCells;
        public TileBase[] tiles;

        public Vector2Int minLocal;
        public Vector2Int maxLocal;

        public int width;
        public int height;
    }

    [Header("Tilemap")]
    [SerializeField]
    private Tilemap outputTilemap;

    [Tooltip("Lewy dolny róg generowanego obszaru w komórkach Tilemapy.")]
    [SerializeField]
    private Vector2Int origin = Vector2Int.zero;

    [Tooltip("Rozmiar domeny generatora w komórkach.")]
    [SerializeField]
    private Vector2Int size = new Vector2Int(128, 128);

    [SerializeField]
    private bool clearTilemapBeforeGeneration = true;

    [Header("Losowość")]
    [SerializeField]
    private int seed = 12345;

    [SerializeField]
    private bool generateOnStart;

    [Header("Limity algorytmu")]
    [Min(1)]
    [Tooltip("Maksymalna liczba wszystkich prób losowania.")]
    [SerializeField]
    private int maximumTotalTrials = 500000;

    [Min(1)]
    [Tooltip(
        "Po tylu kolejnych nieudanych próbach typ zostanie uznany " +
        "za niemożliwy do dalszego wypełnienia."
    )]
    [SerializeField]
    private int maximumFailedTrialsPerType = 10000;

    [Min(0f)]
    [Tooltip(
        "Odległość dla par typów, dla których nie dodano jawnej reguły. " +
        "Wartość 0 oznacza brak ograniczenia poza zakazem nakładania struktur."
    )]
    [SerializeField]
    private float defaultCrossTypeDistance = 0f;

    [Header("Typy struktur")]
    [SerializeField]
    private List<PointTypeDefinition> pointTypes =
        new List<PointTypeDefinition>
        {
            new PointTypeDefinition
            {
                id = "A",
                targetCount = 40,
                minimumSameTypeDistance = 15f
            },

            new PointTypeDefinition
            {
                id = "B",
                targetCount = 25,
                minimumSameTypeDistance = 20f
            }
        };

    [Header("Reguły pomiędzy różnymi typami")]
    [SerializeField]
    private List<PairDistanceRule> pairDistanceRules =
        new List<PairDistanceRule>
        {
            new PairDistanceRule
            {
                firstTypeId = "A",
                secondTypeId = "B",
                minimumDistance = 10f
            }
        };

    [Header("Ostatni wynik")]
    [SerializeField]
    private List<GeneratedPoint> lastGeneratedPoints =
        new List<GeneratedPoint>();

    public IReadOnlyList<GeneratedPoint> LastGeneratedPoints
    {
        get { return lastGeneratedPoints; }
    }

    // BUFOR: Zapobiega alokacji nowej listy w każdej iteracji pętli (GC lag fix)
    private readonly List<int> reusableCandidatesBuffer = new List<int>();

    private void Start()
    {
        if (generateOnStart)
        {
            GeneratePoints();
        }
    }

    [ContextMenu("Generate Structures")]
    public void GeneratePoints()
    {
        Dictionary<string, int> typeIndexById;
        string validationError;

        if (!TryValidateConfiguration(
                out typeIndexById,
                out validationError))
        {
            Debug.LogError(
                "Multi-Class Poisson: " + validationError,
                this);

            return;
        }

        StructureTemplate[] templates;

        if (!TryBuildStructureTemplates(
                out templates,
                out validationError))
        {
            Debug.LogError(
                "Multi-Class Poisson: " + validationError,
                this);

            return;
        }

        float[,] distanceMatrix =
            BuildDistanceMatrix(typeIndexById);

        var random = new System.Random(seed);

        int typeCount = pointTypes.Count;

        int[] acceptedCounts =
            new int[typeCount];

        int[] failedTrials =
            new int[typeCount];

        bool[] exhaustedTypes =
            new bool[typeCount];

        bool[,] occupiedCells =
            new bool[size.x, size.y];

        lastGeneratedPoints.Clear();

        int totalTrials = 0;

        while (totalTrials < maximumTotalTrials)
        {
            int typeIndex =
                ChooseMostUnderfilledType(
                    acceptedCounts,
                    exhaustedTypes,
                    random);

            if (typeIndex < 0)
            {
                break;
            }

            totalTrials++;

            int localX =
                random.Next(0, size.x);

            int localY =
                random.Next(0, size.y);

            Vector2Int candidateCell =
                origin +
                new Vector2Int(localX, localY);

            bool valid =
                IsCandidateValid(
                    candidateCell,
                    typeIndex,
                    templates[typeIndex],
                    distanceMatrix,
                    occupiedCells);

            if (!valid)
            {
                RegisterFailedTrial(
                    typeIndex,
                    failedTrials,
                    exhaustedTypes);

                continue;
            }

            PointTypeDefinition type =
                pointTypes[typeIndex];

            lastGeneratedPoints.Add(
                new GeneratedPoint(
                    type.id,
                    typeIndex,
                    candidateCell));

            ReserveStructureCells(
                candidateCell,
                templates[typeIndex],
                occupiedCells);

            acceptedCounts[typeIndex]++;
            failedTrials[typeIndex] = 0;
        }

        RenderStructures(templates);

        Debug.Log(
            BuildGenerationSummary(
                acceptedCounts,
                exhaustedTypes,
                totalTrials),
            this);
    }

    /// <summary>
    /// Wybiera typ, który jest obecnie najbardziej niedowypełniony.
    /// </summary>
    private int ChooseMostUnderfilledType(
        int[] acceptedCounts,
        bool[] exhaustedTypes,
        System.Random random)
    {
        double lowestFillRate = double.PositiveInfinity;

        // Zamiast tworzyć nową listę (wyciek pamięci GC), używamy bufora klasy
        reusableCandidatesBuffer.Clear();

        for (int i = 0; i < pointTypes.Count; i++)
        {
            PointTypeDefinition type = pointTypes[i];

            if (exhaustedTypes[i])
            {
                continue;
            }

            if (acceptedCounts[i] >= type.targetCount)
            {
                continue;
            }

            double fillRate =
                type.targetCount > 0
                    ? (double)acceptedCounts[i] / type.targetCount
                    : 1.0;

            const double epsilon = 0.0000001;

            if (fillRate < lowestFillRate - epsilon)
            {
                lowestFillRate = fillRate;

                reusableCandidatesBuffer.Clear();
                reusableCandidatesBuffer.Add(i);
            }
            else if (Math.Abs(fillRate - lowestFillRate) <= epsilon)
            {
                reusableCandidatesBuffer.Add(i);
            }
        }

        if (reusableCandidatesBuffer.Count == 0)
        {
            return -1;
        }

        return reusableCandidatesBuffer[random.Next(reusableCandidatesBuffer.Count)];
    }

    /// <summary>
    /// Sprawdza:
    /// 1. czy cała struktura mieści się w domenie,
    /// 2. czy nie nachodzi na wcześniej wygenerowaną strukturę,
    /// 3. czy anchor spełnia reguły odległości względem innych struktur.
    /// </summary>
    private bool IsCandidateValid(
        Vector2Int candidateCell,
        int candidateTypeIndex,
        StructureTemplate candidateTemplate,
        float[,] distanceMatrix,
        bool[,] occupiedCells)
    {
        // ---------------------------------------------------------
        // 1. Sprawdzenie całego bounds struktury
        // ---------------------------------------------------------

        for (int i = 0; i < candidateTemplate.localCells.Length; i++)
        {
            Vector2Int localCell = candidateTemplate.localCells[i];
            Vector2Int globalCell = candidateCell + localCell;

            int localX = globalCell.x - origin.x;
            int localY = globalCell.y - origin.y;

            if (localX < 0 ||
                localX >= size.x ||
                localY < 0 ||
                localY >= size.y)
            {
                return false;
            }

            if (occupiedCells[localX, localY])
            {
                return false;
            }
        }

        // ---------------------------------------------------------
        // 2. Sprawdzenie odległości od istniejących struktur
        // ---------------------------------------------------------

        for (int i = 0; i < lastGeneratedPoints.Count; i++)
        {
            GeneratedPoint existingPoint = lastGeneratedPoints[i];

            float requiredDistance =
                distanceMatrix[
                    candidateTypeIndex,
                    existingPoint.typeIndex];

            long deltaX = candidateCell.x - existingPoint.cell.x;
            long deltaY = candidateCell.y - existingPoint.cell.y;

            double squaredDistance =
                (double)deltaX * deltaX +
                (double)deltaY * deltaY;

            double requiredSquaredDistance =
                (double)requiredDistance * requiredDistance;

            if (squaredDistance < requiredSquaredDistance)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Rezerwuje wszystkie komórki struktury.
    /// Dzięki temu kolejna struktura nie może się z nią pokryć.
    /// </summary>
    private void ReserveStructureCells(
        Vector2Int candidateCell,
        StructureTemplate template,
        bool[,] occupiedCells)
    {
        for (int i = 0; i < template.localCells.Length; i++)
        {
            Vector2Int globalCell =
                candidateCell + template.localCells[i];

            int localX = globalCell.x - origin.x;
            int localY = globalCell.y - origin.y;

            if (localX < 0 ||
                localX >= size.x ||
                localY < 0 ||
                localY >= size.y)
            {
                continue;
            }

            occupiedCells[localX, localY] = true;
        }
    }

    /// <summary>
    /// Odczytuje Tilemap z każdego prefaba i przygotowuje
    /// kompaktową reprezentację tile'i.
    /// </summary>
    private bool TryBuildStructureTemplates(
        out StructureTemplate[] templates,
        out string error)
    {
        templates = new StructureTemplate[pointTypes.Count];
        error = string.Empty;

        for (int typeIndex = 0; typeIndex < pointTypes.Count; typeIndex++)
        {
            PointTypeDefinition type = pointTypes[typeIndex];
            GameObject prefab = type.structurePrefab;

            if (prefab == null)
            {
                error = "Typ \"" + type.id + "\" nie ma przypisanego Structure Prefab.";
                return false;
            }

            Tilemap prefabTilemap = prefab.GetComponentInChildren<Tilemap>(true);

            if (prefabTilemap == null)
            {
                error = "Prefab struktury dla typu \"" + type.id + "\" nie zawiera Tilemapy. Prefab powinien mieć strukturę Grid > Tilemap.";
                return false;
            }

            BoundsInt bounds = prefabTilemap.cellBounds;

            if (bounds.size.x <= 0 || bounds.size.y <= 0)
            {
                error = "Tilemapa prefaba dla typu \"" + type.id + "\" jest pusta.";
                return false;
            }

            TileBase[] block = prefabTilemap.GetTilesBlock(bounds);

            var localCells = new List<Vector2Int>();
            var tiles = new List<TileBase>();

            int minX = int.MaxValue;
            int minY = int.MaxValue;
            int maxX = int.MinValue;
            int maxY = int.MinValue;

            for (int y = 0; y < bounds.size.y; y++)
            {
                for (int x = 0; x < bounds.size.x; x++)
                {
                    int index = x + y * bounds.size.x;
                    TileBase tile = block[index];

                    if (tile == null)
                    {
                        continue;
                    }

                    Vector2Int cell = new Vector2Int(
                        bounds.xMin + x,
                        bounds.yMin + y);

                    localCells.Add(cell);
                    tiles.Add(tile);

                    minX = Mathf.Min(minX, cell.x);
                    minY = Mathf.Min(minY, cell.y);
                    maxX = Mathf.Max(maxX, cell.x);
                    maxY = Mathf.Max(maxY, cell.y);
                }
            }

            if (localCells.Count == 0)
            {
                error = "Tilemapa prefaba dla typu \"" + type.id + "\" nie zawiera żadnych tile'i.";
                return false;
            }

            // Poprawka matematyczna: zaokrąglanie ujemnych wartości przez FloorToInt, 
            // a nie domyślne obcięcie w stronę zera C#.
            int anchorX = Mathf.FloorToInt((minX + maxX) / 2f);
            int anchorY = Mathf.FloorToInt((minY + maxY) / 2f);

            var centeredCells = new Vector2Int[localCells.Count];

            for (int i = 0; i < localCells.Count; i++)
            {
                centeredCells[i] =
                    localCells[i] - new Vector2Int(anchorX, anchorY);
            }

            templates[typeIndex] = new StructureTemplate
            {
                prefab = prefab,
                localCells = centeredCells,
                tiles = tiles.ToArray(),
                minLocal = new Vector2Int(minX - anchorX, minY - anchorY),
                maxLocal = new Vector2Int(maxX - anchorX, maxY - anchorY),
                width = maxX - minX + 1,
                height = maxY - minY + 1
            };
        }

        return true;
    }

    /// <summary>
    /// Wstawia wszystkie struktury na Output Tilemap.
    /// Punkt GeneratedPoint jest środkiem struktury.
    /// </summary>
    private void RenderStructures(StructureTemplate[] templates)
    {
        if (clearTilemapBeforeGeneration)
        {
            outputTilemap.ClearAllTiles();
        }

        if (lastGeneratedPoints.Count == 0)
        {
            return;
        }

        var positions = new List<Vector3Int>();
        var tiles = new List<TileBase>();

        for (int i = 0; i < lastGeneratedPoints.Count; i++)
        {
            GeneratedPoint point = lastGeneratedPoints[i];
            StructureTemplate template = templates[point.typeIndex];

            for (int tileIndex = 0; tileIndex < template.localCells.Length; tileIndex++)
            {
                Vector2Int globalCell =
                    point.cell + template.localCells[tileIndex];

                positions.Add(new Vector3Int(globalCell.x, globalCell.y, 0));
                tiles.Add(template.tiles[tileIndex]);
            }
        }

        if (positions.Count == 0)
        {
            return;
        }

        outputTilemap.SetTiles(positions.ToArray(), tiles.ToArray());
    }

    private void RegisterFailedTrial(
        int typeIndex,
        int[] failedTrials,
        bool[] exhaustedTypes)
    {
        failedTrials[typeIndex]++;

        if (failedTrials[typeIndex] < maximumFailedTrialsPerType)
        {
            return;
        }

        exhaustedTypes[typeIndex] = true;

        Debug.LogWarning(
            "Multi-Class Poisson: typ \"" +
            pointTypes[typeIndex].id +
            "\" został pominięty po " +
            failedTrials[typeIndex] +
            " kolejnych nieudanych próbach. " +
            "Prawdopodobnie nie ma już miejsca spełniającego jego reguły.",
            this);
    }

    private float[,] BuildDistanceMatrix(
        Dictionary<string, int> typeIndexById)
    {
        int count = pointTypes.Count;
        var matrix = new float[count, count];

        for (int row = 0; row < count; row++)
        {
            for (int column = 0; column < count; column++)
            {
                matrix[row, column] =
                    row == column
                        ? Mathf.Max(0f, pointTypes[row].minimumSameTypeDistance)
                        : Mathf.Max(0f, defaultCrossTypeDistance);
            }
        }

        for (int i = 0; i < pairDistanceRules.Count; i++)
        {
            PairDistanceRule rule = pairDistanceRules[i];

            int firstIndex = typeIndexById[rule.firstTypeId.Trim()];
            int secondIndex = typeIndexById[rule.secondTypeId.Trim()];

            float distance = Mathf.Max(0f, rule.minimumDistance);

            matrix[firstIndex, secondIndex] = distance;
            matrix[secondIndex, firstIndex] = distance;
        }

        return matrix;
    }

    [ContextMenu("Clear Generated Tilemap")]
    public void ClearGeneratedTilemap()
    {
        lastGeneratedPoints.Clear();

        if (outputTilemap != null)
        {
            outputTilemap.ClearAllTiles();
        }
    }

    private bool TryValidateConfiguration(
        out Dictionary<string, int> typeIndexById,
        out string error)
    {
        typeIndexById = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        error = string.Empty;

        if (outputTilemap == null)
        {
            error = "Nie przypisano Output Tilemap.";
            return false;
        }

        if (size.x <= 0 || size.y <= 0)
        {
            error = "Rozmiar domeny musi być większy od zera.";
            return false;
        }

        if (pointTypes == null || pointTypes.Count == 0)
        {
            error = "Lista Point Types jest pusta.";
            return false;
        }

        for (int i = 0; i < pointTypes.Count; i++)
        {
            PointTypeDefinition type = pointTypes[i];

            if (type == null)
            {
                error = "Typ o indeksie " + i + " jest pusty.";
                return false;
            }

            if (string.IsNullOrWhiteSpace(type.id))
            {
                error = "Typ o indeksie " + i + " nie ma identyfikatora.";
                return false;
            }

            string normalizedId = type.id.Trim();

            if (typeIndexById.ContainsKey(normalizedId))
            {
                error = "Identyfikator typu \"" + normalizedId + "\" występuje więcej niż raz.";
                return false;
            }

            if (type.structurePrefab == null)
            {
                error = "Typ \"" + normalizedId + "\" nie ma przypisanego Structure Prefab.";
                return false;
            }

            if (type.targetCount < 0)
            {
                error = "Target Count typu \"" + normalizedId + "\" nie może być ujemny.";
                return false;
            }

            typeIndexById.Add(normalizedId, i);
        }

        var existingPairs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < pairDistanceRules.Count; i++)
        {
            PairDistanceRule rule = pairDistanceRules[i];

            if (rule == null)
            {
                error = "Reguła odległości o indeksie " + i + " jest pusta.";
                return false;
            }

            string first = rule.firstTypeId.Trim();
            string second = rule.secondTypeId.Trim();

            if (!typeIndexById.ContainsKey(first))
            {
                error = "Reguła odwołuje się do nieznanego typu \"" + first + "\".";
                return false;
            }

            if (!typeIndexById.ContainsKey(second))
            {
                error = "Reguła odwołuje się do nieznanego typu \"" + second + "\".";
                return false;
            }

            if (string.Equals(first, second, StringComparison.OrdinalIgnoreCase))
            {
                error = "Nie twórz reguły pary " + first + "–" + second + ". Odległość wewnątrz typu ustaw w Point Types.";
                return false;
            }

            string pairKey = string.Compare(first, second, StringComparison.OrdinalIgnoreCase) < 0
                ? first + "|" + second
                : second + "|" + first;

            if (!existingPairs.Add(pairKey))
            {
                error = "Para \"" + first + "–" + second + "\" została zdefiniowana więcej niż raz.";
                return false;
            }
        }

        return true;
    }

    private string BuildGenerationSummary(
        int[] acceptedCounts,
        bool[] exhaustedTypes,
        int totalTrials)
    {
        var builder = new StringBuilder();

        builder.AppendLine("Multi-Class Poisson zakończył generowanie.");
        builder.AppendLine("Próby: " + totalTrials);
        builder.AppendLine("Łączna liczba struktur: " + lastGeneratedPoints.Count);

        for (int i = 0; i < pointTypes.Count; i++)
        {
            builder.Append(pointTypes[i].id);
            builder.Append(": ");
            builder.Append(acceptedCounts[i]);
            builder.Append("/");
            builder.Append(pointTypes[i].targetCount);

            if (exhaustedTypes[i])
            {
                builder.Append(" — brak miejsca");
            }

            builder.AppendLine();
        }

        return builder.ToString();
    }

    private void OnValidate()
    {
        size.x = Mathf.Max(1, size.x);
        size.y = Mathf.Max(1, size.y);

        maximumTotalTrials = Mathf.Max(1, maximumTotalTrials);
        maximumFailedTrialsPerType = Mathf.Max(1, maximumFailedTrialsPerType);
        defaultCrossTypeDistance = Mathf.Max(0f, defaultCrossTypeDistance);
    }
}