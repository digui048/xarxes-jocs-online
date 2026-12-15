using System.Collections.Generic;
using UnityEngine;

// The scenery of a round: a beanstalk per player, all of them the same. It is not replicated, every PC
// builds each one from the seed when it sees a capsule that needs it
public class Beanstalks
{
    public const int Levels = 150;   // more than anybody can climb in a round

    const float ColumnSpacing = 4f;
    const float LevelHeight = 1.2f;
    const float LeafOffset = 0.9f;
    const float LeafThickness = 0.15f;
    const float ClimberHalfHeight = 0.6f;

    static readonly Color StalkColor = new Color(0.25f, 0.5f, 0.2f);
    static readonly Color LeafColor = new Color(0.35f, 0.75f, 0.25f);
    static readonly Color GroundColor = new Color(0.45f, 0.3f, 0.2f);

    readonly int[] m_sides;
    readonly HashSet<int> m_built = new HashSet<int>();
    readonly Material m_baseMaterial;
    readonly Dictionary<Color, Material> m_materials = new Dictionary<Color, Material>();

    public float Left { get; private set; }    // of the ones already built
    public float Right { get; private set; }

    public Beanstalks(int seed, Material baseMaterial)
    {
        m_sides = LeafSides(seed, Levels);
        m_baseMaterial = baseMaterial;
    }

    public void Build(int column)
    {
        if (!m_built.Add(column)) return;

        float x = ColumnX(column);
        Left = Mathf.Min(Left, x);
        Right = Mathf.Max(Right, x);

        Block(PrimitiveType.Cube, new Vector3(x, -0.1f, 0f), new Vector3(ColumnSpacing, 0.2f, 4f), GroundColor);
        BuildStalk(x);
    }

    // -1 left, 1 right. Never more than 3 leaves in a row on one side
    public static int[] LeafSides(int seed, int count)
    {
        System.Random random = new System.Random(seed);
        int[] sides = new int[count];
        int run = 0;
        for (int i = 0; i < count; i++)
        {
            int side = random.Next(2) == 0 ? -1 : 1;
            run = i > 0 && side == sides[i - 1] ? run + 1 : 1;
            if (run > 3)
            {
                side = -side;
                run = 1;
            }
            sides[i] = side;
        }
        return sides;
    }

    // Levels go from 1 to Levels, 0 is the ground
    public int Side(int level)
    {
        return m_sides[level - 1];
    }

    // Where a capsule stands. On the ground, in front of the stalk
    public Vector3 Stand(int column, int level)
    {
        float x = ColumnX(column);
        if (level == 0) return new Vector3(x, ClimberHalfHeight, -0.6f);
        return new Vector3(x + Side(level) * LeafOffset, level * LevelHeight + LeafThickness / 2f + ClimberHalfHeight, 0f);
    }

    // The first one in the middle, then one to each side: 0, 1, -1, 2, -2... A new one moves nobody
    static float ColumnX(int column)
    {
        int steps = (column + 1) / 2;
        return (column % 2 == 1 ? steps : -steps) * ColumnSpacing;
    }

    void BuildStalk(float x)
    {
        float top = Levels * LevelHeight;

        Block(PrimitiveType.Cylinder, new Vector3(x, top / 2f, 0f), new Vector3(0.25f, top / 2f, 0.25f), StalkColor);
        for (int level = 1; level <= Levels; level++)
        {
            Vector3 leaf = new Vector3(x + Side(level) * LeafOffset, level * LevelHeight, 0f);
            Block(PrimitiveType.Cube, leaf, new Vector3(1.2f, LeafThickness, 0.8f), LeafColor);
        }
    }

    // Nothing here uses physics, so the colliders go away. One material per colour, shared
    void Block(PrimitiveType type, Vector3 position, Vector3 scale, Color color)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        Object.Destroy(go.GetComponent<Collider>());
        go.transform.position = position;
        go.transform.localScale = scale;

        Material material;
        if (!m_materials.TryGetValue(color, out material))
        {
            material = new Material(m_baseMaterial);
            material.color = color;
            m_materials[color] = material;
        }
        go.GetComponent<Renderer>().sharedMaterial = material;
    }
}
