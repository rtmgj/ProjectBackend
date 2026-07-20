print("SCRIPT START", flush=True)

import os
import sys
import json

import FreeCAD
import importDXF


def analyze_dxf(file_path):
    doc = FreeCAD.newDocument("AnalysisDoc")

    try:
        print("Importing DXF...", flush=True)

        # DXF importer
        importDXF.insert(file_path, doc.Name)

        doc.recompute()

        total_length = 0.0
        xmin = ymin = float("inf")
        xmax = ymax = float("-inf")
        pierce_count = 0
        has_geometry = False

        print(f"Objects in document: {len(doc.Objects)}", flush=True)

        for obj in doc.Objects:
            print("Object:", obj.Name, obj.TypeId, flush=True)

            if not hasattr(obj, "Shape"):
                continue

            shape = obj.Shape

            if shape.isNull():
                continue

            if len(shape.Edges) == 0:
                continue

            has_geometry = True

            total_length += sum(edge.Length for edge in shape.Edges)

            # Pierce = lazerin daldığı her kapalı kontur (dış çevre + delikler).
            # Açık çizgiler (kapanmayan wire'lar) pierce sayılmaz.
            closed_wires = [w for w in shape.Wires if w.isClosed()]
            if closed_wires:
                pierce_count += len(closed_wires)
            else:
                # Kapalı kontur yoksa ama kesilecek geometri varsa,
                # tek bir dalış olarak say.
                pierce_count += 1

            bb = shape.BoundBox

            xmin = min(xmin, bb.XMin)
            ymin = min(ymin, bb.YMin)
            xmax = max(xmax, bb.XMax)
            ymax = max(ymax, bb.YMax)

        if not has_geometry:
            xmin = ymin = xmax = ymax = 0

        return {
            "success": True,
            "width": round(xmax - xmin, 2),
            "height": round(ymax - ymin, 2),
            "total_length_mm": round(total_length, 2),
            "pierce_count": pierce_count,
            "has_geometry": has_geometry,
        }

    except Exception as e:
        import traceback
        traceback.print_exc()

        return {
            "success": False,
            "error": str(e),
        }

    finally:
        try:
            FreeCAD.closeDocument(doc.Name)
        except Exception:
            pass


print("__name__ =", __name__, flush=True)

DXF_FILE = os.environ.get("DXF_FILE")
OUTPUT_FILE = os.environ.get("OUTPUT_FILE")

print("DXF_FILE =", DXF_FILE, flush=True)
print("OUTPUT_FILE =", OUTPUT_FILE, flush=True)

if not DXF_FILE:
    raise RuntimeError("DXF_FILE environment variable is not set")

if not OUTPUT_FILE:
    raise RuntimeError("OUTPUT_FILE environment variable is not set")

result = analyze_dxf(DXF_FILE)

print(result, flush=True)

with open(OUTPUT_FILE, "w") as f:
    json.dump(result, f, indent=2)

print("Saved to", OUTPUT_FILE, flush=True)
