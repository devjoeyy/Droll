namespace Droll.Server.Inference;

public class LoopDetector
{
    public const int LoopLength = 600;
    public const int CountingLoopLength = 1500;

    private readonly Repetition _exact = new(LoopLength);
    private readonly Repetition _counting = new(CountingLoopLength);
    private bool _inNumber;

    public bool Add(int token, string text)
    {
        var looping = _exact.Add(token);
        var number = text.Length > 0 && text.All(char.IsAsciiDigit);
        if (!number || !_inNumber) looping |= _counting.Add(number ? -1 : token);
        _inNumber = number;
        return looping;
    }

    private class Repetition(int length)
    {
        private const int MaxPeriod = 120;
        private readonly int[] _recent = new int[MaxPeriod];
        private readonly int[] _matches = new int[MaxPeriod + 1];
        private int _count;

        public bool Add(int token)
        {
            var looping = false;
            for (var period = 1; period <= Math.Min(MaxPeriod, _count); period++)
            {
                _matches[period] = _recent[(_count - period) % MaxPeriod] == token ? _matches[period] + 1 : 0;
                looping |= _matches[period] + period >= length;
            }
            _recent[_count++ % MaxPeriod] = token;
            return looping;
        }
    }
}
