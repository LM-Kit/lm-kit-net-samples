using LMKit.Data;
using LMKit.Extraction.Ocr;
using LMKit.Model;
using System.Diagnostics;
using System.Text;

namespace vlm_ocr
{
    internal class Program
    {
        private static bool _isDownloading;

        private static readonly (VlmOcrIntent Intent, string Description)[] OcrIntents =
        [
            (VlmOcrIntent.Undefined,          "Auto (model default)"),
            (VlmOcrIntent.PlainText,          "Plain text OCR"),
            (VlmOcrIntent.Markdown,           "Markdown conversion"),
            (VlmOcrIntent.TableRecognition,   "Table recognition"),
            (VlmOcrIntent.FormulaRecognition, "Formula recognition"),
            (VlmOcrIntent.ChartRecognition,   "Chart recognition"),
            (VlmOcrIntent.OcrWithCoordinates, "OCR with text coordinates"),
            (VlmOcrIntent.SealRecognition,    "Seal / stamp recognition"),
            (VlmOcrIntent.LayoutAnalysis,     "Layout analysis (regions with category, box, and content)")
        ];

        private static void Main(string[] args)
        {
            Console.InputEncoding = Encoding.UTF8;
            Console.OutputEncoding = Encoding.UTF8;

            Console.Clear();
            Console.WriteLine("Please select the model you want to use:\n");
            Console.WriteLine("0 - PaddlePaddle PaddleOCR VL 1.8 0.9B  (~1 GB VRAM) (recommended)");
            Console.WriteLine("1 - Z.ai GLM-OCR 0.9B                   (~1 GB VRAM)");
            Console.WriteLine("2 - LightOn LightOnOCR 3 0.8B           (~2 GB VRAM)");
            Console.WriteLine("3 - LightOn LightOnOCR 3 4B              (~5 GB VRAM)");
            Console.WriteLine("4 - INF Tech Infinity-Parser2 Flash 2B  (~2 GB VRAM)");
            Console.WriteLine("5 - Z.ai GLM-V 4.6 Flash 10B            (~7 GB VRAM)");
            Console.WriteLine("6 - MiniCPM o 4.5 9B                    (~5.9 GB VRAM)");
            Console.WriteLine("7 - Alibaba Qwen 3.5 2B                 (~2 GB VRAM)");
            Console.WriteLine("8 - Alibaba Qwen 3.5 4B                 (~3.5 GB VRAM)");
            Console.WriteLine("9 - Alibaba Qwen 3.5 9B                 (~7 GB VRAM)");
            Console.WriteLine("10 - Google Gemma 4 E4B                    (~6 GB VRAM)");
            Console.WriteLine("11 - Alibaba Qwen 3.8 27B                 (~18 GB VRAM)");
            Console.WriteLine("12 - Alibaba Qwen4 35B-A3B             (~32 GiB weights)");
            Console.WriteLine("13 - Mistral Ministral 3 8B               (~6.5 GB VRAM)");
            Console.WriteLine("14 - Google Gemma 4 26B-A4B               (~18 GB VRAM)");
            Console.WriteLine("15 - IBM Granite Docling V2 500M          (~0.46 GB weights)");
            Console.WriteLine("16 - IBM Granite Docling V2 2B             (~1.7 GB weights)");
            Console.Write("\nOther entry: A custom model URI\n\n> ");

            string input = Console.ReadLine()?.Trim() ?? "0";
            LM model = LoadModel(input);
            IReadOnlyList<VlmOcrIntent> supportedIntents = VlmOcr.GetSupportedIntents(model);
            var availableIntents = OcrIntents
                .Where(option => option.Intent == VlmOcrIntent.Undefined || supportedIntents.Contains(option.Intent))
                .ToArray();

            Console.Clear();
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine("LM-Kit VLM OCR Demo");
            Console.ResetColor();

            while (true)
            {
                Attachment? attachment = null;

                while (true)
                {
                    Console.ForegroundColor = ConsoleColor.Green;
                    Console.Write("Assistant");
                    Console.ResetColor();
                    Console.Write(" - enter image or document path (or 'q' to quit):\n> ");

                    string path = Console.ReadLine() ?? string.Empty;
                    path = path.Trim();

                    if (string.Equals(path, "q", StringComparison.OrdinalIgnoreCase))
                    {
                        Console.WriteLine("\nDemo ended. Press any key to exit.");
                        Console.ReadKey();
                        return;
                    }

                    try
                    {
                        attachment = new Attachment(path);
                        Console.WriteLine();
                        break;
                    }
                    catch (Exception e)
                    {
                        Console.ForegroundColor = ConsoleColor.Red;
                        Console.WriteLine($"\nError: Unable to open '{path}'.");
                        Console.WriteLine($"Details: {e.Message}");
                        Console.ResetColor();
                        Console.WriteLine("\nPlease check the file path and permissions, then try again.\n");
                    }
                }

                VlmOcrIntent selectedIntent = SelectIntent(availableIntents);
                VlmOcr ocr = new VlmOcr(model, selectedIntent);

                for (int pageIndex = 0; pageIndex < attachment.PageCount; pageIndex++)
                {
                    Console.ForegroundColor = ConsoleColor.Blue;
                    Console.WriteLine($"\n---------- Result page {pageIndex + 1}/{attachment.PageCount} ----------");
                    Console.ResetColor();

                    Stopwatch sw = Stopwatch.StartNew();
                    var result = ocr.Run(attachment, pageIndex);
                    sw.Stop();

                    Console.WriteLine(result.NormalizedText);

                    double elapsedSeconds = sw.Elapsed.TotalSeconds;

                    Console.ForegroundColor = ConsoleColor.Blue;
                    Console.WriteLine("\n---------- Stats ----------");
                    Console.WriteLine($" intent       : {ocr.Intent}");
                    Console.WriteLine($" elapsed time : {elapsedSeconds:F2} s");
                    Console.WriteLine($" gen. tokens  : {result.TextGeneration.GeneratedTokens.Count}");
                    Console.WriteLine($" stop reason  : {result.TextGeneration.TerminationReason}");
                    Console.WriteLine($" quality      : {Math.Round(result.TextGeneration.QualityScore, 2)}");
                    Console.WriteLine($" speed        : {Math.Round(result.TextGeneration.TokenGenerationRate, 2)} tok/s");
                    Console.WriteLine($" ctx usage    : {result.TextGeneration.ContextTokens.Count}/{result.TextGeneration.ContextSize}");
                    Console.ResetColor();

                    Console.ForegroundColor = ConsoleColor.DarkGray;
                    Console.WriteLine("----------------------------");
                    Console.ResetColor();
                }

                Console.Write("Press Enter to process another file, or type 'q' to quit: ");
                string again = Console.ReadLine() ?? string.Empty;

                if (string.Equals(again.Trim(), "q", StringComparison.OrdinalIgnoreCase))
                {
                    Console.WriteLine("\nDemo ended. Press any key to exit.");
                    Console.ReadKey();
                    break;
                }

                Console.Clear();
                Console.ForegroundColor = ConsoleColor.Cyan;
                Console.WriteLine("LM-Kit VLM OCR Demo");
                Console.ResetColor();
                Console.WriteLine("Type the path to an image or document (or 'q' to quit).\n");
            }
        }

        private static VlmOcrIntent SelectIntent((VlmOcrIntent Intent, string Description)[] availableIntents)
        {
            Console.ForegroundColor = ConsoleColor.Yellow;
            Console.WriteLine("Select OCR intent:\n");
            Console.ResetColor();

            for (int i = 0; i < availableIntents.Length; i++)
            {
                string marker = i == 0 ? " (default)" : "";
                Console.WriteLine($"  {i} - {availableIntents[i].Description}{marker}");
            }

            Console.Write("\n> ");
            string modeInput = Console.ReadLine()?.Trim() ?? "0";

            if (int.TryParse(modeInput, out int index) &&
                index >= 0 &&
                index < availableIntents.Length)
            {
                Console.ForegroundColor = ConsoleColor.DarkGray;
                Console.WriteLine($"Using intent: {availableIntents[index].Intent}");
                Console.ResetColor();
                return availableIntents[index].Intent;
            }

            Console.ForegroundColor = ConsoleColor.DarkGray;
            Console.WriteLine($"Using default intent: {availableIntents[0].Intent}");
            Console.ResetColor();
            return availableIntents[0].Intent;
        }

        private static LM LoadModel(string input)
        {
            string? modelId = input switch
            {
                "0" => "paddleocr-vl-1.8:0.9b",
                "1" => "glm-ocr",
                "2" => "lightonocr-3:0.8b",
                "3" => "lightonocr-3:4b",
                "4" => "infinity-parser2-flash",
                "5" => "glm-4.6v-flash",
                "6" => "minicpm-o-45",
                "7" => "qwen3.5:2b",
                "8" => "qwen3.5:4b",
                "9" => "qwen3.5:9b",
                "10" => "gemma4:e4b",
                "11" => "qwen3.8:27b",
                "12" => "qwen4:35b-a3b",
                "13" => "ministral3:8b",
                "14" => "gemma4:26b-a4b",
                "15" => "granite-docling-v2:500m",
                "16" => "granite-docling-v2:2b",
                _ => null
            };

            if (modelId != null)
            {
                return LM.LoadFromModelID(
                    modelId,
                    downloadingProgress: OnDownloadProgress,
                    loadingProgress: OnLoadProgress);
            }

            return new LM(
                new Uri(input.Trim('"')),
                downloadingProgress: OnDownloadProgress,
                loadingProgress: OnLoadProgress);
        }

        private static bool OnDownloadProgress(string path, long? contentLength, long bytesRead)
        {
            _isDownloading = true;
            if (contentLength.HasValue)
            {
                double percent = (double)bytesRead / contentLength.Value * 100;
                Console.Write($"\rDownloading: {percent:F1}%   ");
            }
            else
            {
                Console.Write($"\rDownloading: {bytesRead / 1024.0 / 1024.0:F1} MB   ");
            }
            return true;
        }

        private static bool OnLoadProgress(float progress)
        {
            if (_isDownloading) { Console.WriteLine(); _isDownloading = false; }
            Console.Write($"\rLoading: {progress * 100:F0}%   ");
            return true;
        }
    }
}
