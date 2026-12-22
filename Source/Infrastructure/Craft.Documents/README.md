# Craft.Documents

Optional document processing extracted from Craft.Utilities, so ordinary utility consumers
do not restore OpenXML, PdfPig or Markdig. Add a reference to this project/package for existing
`Craft.Utilities.Helpers.Text.TextExtractor` and `TextConverters` types. Their public namespaces
and behaviors are retained; rebuild consuming assemblies after the move.

- PDF/DOCX text extraction; malformed supported documents return empty, file access errors propagate.
  Binary DOC and OCR are intentionally unsupported.
- Basic CommonMark-to-RTF conversion; user text is escaped, Unicode preserved and raw HTML is literal.

Regression tests remain in the existing utility coverage suite so the cross-platform 100% helper
line/branch gate covers both assemblies. The CI collection explicitly includes Craft.Documents.
