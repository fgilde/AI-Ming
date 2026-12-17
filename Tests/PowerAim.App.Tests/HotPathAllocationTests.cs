using System.Drawing;
using Microsoft.ML.OnnxRuntime.Tensors;
using PowerAim.AI;

namespace PowerAim.App.Tests;

/// <summary>Per-frame work that must stay cheap: these run for every captured frame.</summary>
public class HotPathAllocationTests
{
    [Fact]
    public void Reading_a_frame_without_detections_allocates_next_to_nothing()
    {
        // 640 single-class model: 8400 anchors x 5 values, all below the confidence threshold.
        var tensor = new DenseTensor<float>([1, 5, 8400]);
        var classes = new Dictionary<int, string> { [0] = "Enemy" };
        List<Prediction> Parse() => PredictionFilter.CreatePredictions(tensor, new Rectangle(0, 0, 640, 640), 640, 0, 1,
            classes, 0.5f, null, 0, 640, 0, 640);

        Parse(); // JIT
        long before = GC.GetAllocatedBytesForCurrentThread();
        Parse();
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;

        // The tensor indexer cost one int[3] per value read: 1.7 MB for this frame.
        Assert.True(bytes < 4096, $"{bytes} bytes allocated for one empty frame");
    }
}
