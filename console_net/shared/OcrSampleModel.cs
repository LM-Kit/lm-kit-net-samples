using LMKit.Model;

internal static class OcrSampleModel
{
    internal const string PaddleOcrId = "paddleocr-vl-1.8:0.9b";

    internal static LM Load(
        string modelId,
        LM.ModelDownloadingProgressCallback downloadingProgress,
        LM.ModelLoadingProgressCallback loadingProgress)
    {
        // The samples also run against released SDKs that predate the catalog entry.
        if (modelId == PaddleOcrId && ModelCard.GetPredefinedModelCardByModelID(modelId) is null)
        {
            var archive = new Uri("https://huggingface.co/lm-kit/paddle-ocr-vl-1.8-lmk/resolve/main/paddle-ocr-vl-1.8-Q4_K_M.lmk");
            return new LM(archive, downloadingProgress: downloadingProgress, loadingProgress: loadingProgress);
        }

        return LM.LoadFromModelID(modelId, downloadingProgress: downloadingProgress, loadingProgress: loadingProgress);
    }
}
