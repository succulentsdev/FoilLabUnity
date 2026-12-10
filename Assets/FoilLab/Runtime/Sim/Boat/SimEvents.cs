// SimEvents.cs — what the physics noticed this step, for audio / spray / camera shake / HUD: a fixed ring of plain structs,
// filled by FoilSim (Realism) and drained by the presentation each frame. Never allocates after construction.
namespace FoilLab.Sim
{
    public enum SimEventKind { Splash, FoilBreach, FoilReattach, Slam, Capsize, Righted, Grounding, NumericFault }

    public struct SimEvent
    {
        public SimEventKind Kind;
        public double T, X, Y, Z;      // sim time; world position (web frame: x, height, z)
        public double Magnitude;       // kind-specific: impact speed (m/s), slam force / weight, penetration (m)
        public int Side;               // 0 port, 1 starboard, −1 none
    }

    public sealed class SimEventBuffer
    {
        readonly SimEvent[] _ring;
        int _head, _count;
        public int Dropped { get; private set; }

        public SimEventBuffer(int capacity = 64) { _ring = new SimEvent[capacity]; }

        public int Count => _count;
        /// <summary>The i-th oldest event still held (0 ≤ i < Count).</summary>
        public SimEvent this[int i] => _ring[(_head + i) % _ring.Length];

        public void Push(SimEventKind kind, double t, double x, double y, double z, double mag, int side = -1)
        {
            if (_count == _ring.Length) { _head = (_head + 1) % _ring.Length; _count--; Dropped++; }
            _ring[(_head + _count) % _ring.Length] = new SimEvent { Kind = kind, T = t, X = x, Y = y, Z = z, Magnitude = mag, Side = side };
            _count++;
        }

        public void Clear() { _head = 0; _count = 0; }
    }
}
