using System.Diagnostics;
using System.Text;
using KeelCompare.Application;
using KeelCompare.Core;

var comparer = new TextComparer();
var options = new ComparisonOptions();

Console.WriteLine($"{"Input",-35} {"Median ms",12} {"Allocated KiB",15} {"Edits",10}");
string original = Lines(i => $"Row {i}");
string singleChange = Lines(i => i == 50_000 ? "changed" : $"Row {i}");
Measure("100k lines, one change", original, singleChange);
Measure("100k lines + alignment", original, singleChange, align: true);
Measure("100k identical + alignment", original, original, align: true);
Measure("100k lines, sparse edits", original, Lines(i => i % 1000 == 0 ? "changed" : $"Row {i}"));
Measure("100k lines, disjoint", original, Lines(i => $"Other {i}"));
Measure("100k lines, repeated anchors", Lines(i => i % 2 == 0 ? "old" : "keep"),
    Lines(i => i % 2 == 0 ? "new" : "keep"));

string words = string.Concat(Enumerable.Repeat("hello world ", 40_000));
Measure("960k prose, all levels", words + "one " + words, words + "two " + words, true);
string ascii = new('a', 500_000);
Measure("1M identifier, all levels", ascii + 'x' + ascii, ascii + 'y' + ascii, true);
string unicode = string.Concat(Enumerable.Repeat("e\u0301中", 40_000));
Measure("240k Unicode, all levels", unicode + 'x' + unicode, unicode + 'y' + unicode, true);

static string Lines(Func<int, string> line)
{
    var builder = new StringBuilder();
    for (int i = 0; i < 100_000; i++)
        builder.Append(line(i)).Append('\n');
    return builder.ToString();
}

void Measure(string name, string left, string right, bool refine = false, bool align = false)
{
    // Medians of warmed calls. Construction of input strings is outside the measurement.
    const int samples = 7;
    double[] times = new double[samples];
    long[] allocations = new long[samples];
    int count = 0;
    for (int run = -2; run < samples; run++)
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();
        var result = comparer.Compare(left, right, options);
        count = result.Changes.Length;
        if (align)
            _ = LineAlignment.Create(result);
        if (refine)
        {
            count = 0;
            for (int i = 0; i < result.Changes.Length; i++)
            {
                var words = result.CompareWords(i);
                for (int j = 0; j < words.Changes.Length; j++)
                    count += words.CompareCharacters(j).Length;
            }
        }

        var elapsed = Stopwatch.GetElapsedTime(start);
        if (run < 0)
            continue;
        times[run] = elapsed.TotalMilliseconds;
        allocations[run] = GC.GetAllocatedBytesForCurrentThread() - before;
    }

    Array.Sort(times);
    Array.Sort(allocations);
    Console.WriteLine($"{name,-35} {times[samples / 2],12:F2} {allocations[samples / 2] / 1024.0,15:F1} {count,10}");
}
