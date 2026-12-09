# VLM OCR

A demo for extracting text and page structure from images and documents with LM-Kit.NET vision-language OCR models.

## Features

- Extract plain text from images, PDFs, and scanned documents using vision-language models
- Dedicated PaddleOCR VL mode selection: general OCR, table recognition, formula recognition, chart recognition, text spotting, seal recognition
- Granite Docling V2 500M and 2B produce Markdown, plain text, HTML tables, LaTeX formulas, and categorized layout regions
- Support for multiple VLMs: PaddleOCR VL, GLM-OCR, GLM-V 4.6, LightOnOCR, MiniCPM, Qwen 3.5, Gemma 4, Ministral 3
- Multi-page document processing
- Real-time performance statistics (speed, token usage, quality score)

## Prerequisites

- .NET 8.0 or later
- LM-Kit.NET SDK
- Sufficient RAM or VRAM for the selected model. Weight sizes are listed in the model menu.

## Usage

1. Run the application
2. Select a vision-language model (`paddleocr-vl-1.8:0.9b` is the recommended default)
3. Enter the path to an image or document file
4. Choose an OCR intent available for the model. Select **Markdown** or **Layout analysis** with Granite Docling V2.
5. View the normalized output for each page

## Supported Formats

- Documents: PDF, DOCX, XLSX, PPTX, EML, MBOX (single and multi-page)
- Images: PNG, JPG, TIFF, BMP, and other common formats
- Scanned documents
