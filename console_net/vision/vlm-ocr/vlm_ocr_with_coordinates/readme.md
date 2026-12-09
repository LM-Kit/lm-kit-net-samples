# VLM OCR with Coordinates

A demo for extracting positioned regions from images and documents using LM-Kit.NET vision-language OCR models, and drawing the detected regions onto annotated output images. Depending on the selected model, the demo performs line-level text spotting or full semantic layout analysis with one color per region category.

## Features

- Detect regions with bounding-box coordinates using vision-language models
- Full layout analysis with Granite Docling V2, Infinity-Parser2, and LightOnOCR 3. Region categories such as title, text, table, formula, and figure are available through `TextElement.Category`.
- Category-aware rendering: each layout category is drawn with its own border color, with a matching color legend in the console
- Typed region content: tables carry HTML, formulas carry LaTeX, other categories carry Markdown
- Figure regions include their bounding box and any description supplied by the model
- Line-level text spotting with PaddleOCR VL
- Support for images (PNG, JPEG, TIFF, BMP, WebP) and multi-page documents (PDF)
- Per-region output: category, content preview, position (x, y), and size (width, height)
- Real-time performance statistics (speed, token usage, quality score)

## Prerequisites

- .NET 8.0 or later
- LM-Kit.NET SDK
- Sufficient VRAM for the selected model (~1 GB for PaddleOCR VL 1.8, ~2 GB for Infinity-Parser2 Flash or LightOnOCR 3 0.8B, ~5 GB for LightOnOCR 3 4B)

## Usage

1. Run the application
2. Select a model:
   - **PaddleOCR VL 0.9B**: line-level text spotting
   - **Infinity-Parser2 Flash 2B**: full layout analysis with region categories
   - **LightOnOCR 3 0.8B / 4B**: full layout analysis with region categories, image descriptions and chart data tables
   - **Granite Docling V2 500M / 2B** offers full layout analysis with reading order, region categories, and source-image coordinates
3. Enter the path to an image or document file
4. View the detected regions with categories and coordinates in the console
5. Find the annotated image saved next to the original file, with one border color per category

## How It Works

The demo queries `VlmOcr.GetSupportedIntents(model)` and picks the richest spatial intent the loaded model supports:

- **`VlmOcrIntent.LayoutAnalysis`** (Infinity-Parser2): the model runs its native doc2json task and returns every layout element with a bounding box, a semantic category, and typed content (HTML for tables, LaTeX for formulas, Markdown otherwise), sorted in human reading order. LM-Kit.NET parses this payload into `TextElement` instances whose `Category` property carries the classification, and maps the normalized grid coordinates back to the original image's pixel space through the preprocessing transform chain. Text-free regions (figures) keep their bounding box. The raw machine-readable JSON payload remains available through `VlmOcrResult.NormalizedText`.
- **`VlmOcrIntent.LayoutAnalysis`** (LightOnOCR 3): the model runs its grounding mode, which opens every block of the page with its label and a bounding box on the same normalized grid. LM-Kit.NET rewrites the blocks into the same layout payload and `TextElement` instances; a figure region's text is the model's short description of the image, or the data table of a chart.
- **`VlmOcrIntent.LayoutAnalysis`** (Granite Docling V2) converts the model's DocLang into the same layout payload. The demo draws block-level boxes over the source page.
- **`VlmOcrIntent.OcrWithCoordinates`** (PaddleOCR VL): the model emits each text line followed by eight normalized location tokens (four corners). LM-Kit.NET translates the tokens back to source-image pixel coordinates.

For each detected region, the demo:

- Prints the category tag (colored), a one-line content preview, and the bounding box
- Draws a rectangle on the image using the `Canvas` drawing API, colored by category
- Prints a legend mapping the categories present on the page to their colors
- Saves the annotated result as a PNG file

For multi-page documents (e.g. PDF), each page is processed and annotated individually.

## Region Colors (Layout Analysis)

| Category | Color |
|----------|-------|
| Title | Purple |
| Text | Blue |
| Table / captions | Green shades |
| Formula / captions | Teal shades |
| Figure / captions | Orange shades |
| Header / Footer / footnotes | Gray shades |
| Unclassified text line (spotting) | Red |

## Supported Formats

- Images: PNG, JPG, JPEG, TIFF, BMP, WebP
- Documents: PDF (multi-page)
