import bpy
import bmesh
import math
import os
import sys
from mathutils import Vector, Matrix, Euler

PARTS_DIR = os.path.dirname(os.path.abspath(__file__))
COMMON_PARTS_DIR = os.path.abspath(os.path.join(PARTS_DIR, "..", "..", "common_parts"))
if COMMON_PARTS_DIR not in sys.path:
    sys.path.insert(0, COMMON_PARTS_DIR)

from parts_lib import (
    clear_scene,
    make_preview_mat,
    add_box,
    add_cyl,
    add_bolt,
    add_hollow_ring_z,
    create_part_mesh,
    render_part_preview,
)


def build_capacitor_reactor():
    """
    Independent high-detail sub-part: Frameless Exposed Pulse Capacitor Bank (v3 Clean Low-Mounted Spec).
    - Removed outer boxy cage & I-beam guardrail frame per user feedback!
    - Low-profile bolted dark-gunmetal mounting tray + circular cell retaining collars.
    - 4 exposed matte dark-grey (#383C42) cylindrical pulse capacitor cells with high-voltage orange (#D97724) warning rings.
    - Ceramic umbrella bushings + heavy copper HV busbars feeding straight forward into the turret breech.
    Local origin (0, 0, 0) = bottom center of the mounting plate.
    """
    clear_scene()

    mat_iron = make_preview_mat("Mat_CastIron", (0.141, 0.157, 0.188), metallic=0.88, roughness=0.45)
    mat_cap_grey = make_preview_mat("Mat_CapacitorDarkGrey", (0.220, 0.235, 0.259), metallic=0.35, roughness=0.62)
    mat_hv_orange = make_preview_mat("Mat_HVOrange", (0.851, 0.467, 0.141), metallic=0.14, roughness=0.48)
    mat_copper = make_preview_mat("Mat_CopperCoil", (0.76, 0.40, 0.18), metallic=0.92, roughness=0.34)
    mat_ceramic = make_preview_mat("Mat_CeramicInsulator", (0.82, 0.79, 0.72), metallic=0.05, roughness=0.28)

    cell_coords = [(-0.24, -0.34), (0.24, -0.34), (-0.24, 0.34), (0.24, 0.34)]

    # 1. Clean Low-Profile Bolted Gunmetal Mounting Baseplate & Cell Retaining Collars (Cap_BaseMount)
    bm_base = bmesh.new()
    add_box(bm_base, (0.0, 0.0, 0.06), (1.04, 1.44, 0.12))
    for sx in (-0.46, 0.46):
        for sy in (-0.64, 0.64):
            add_bolt(bm_base, (sx, sy, 0.135), radius=0.026, height=0.022)
    for cx, cy in cell_coords:
        # Low circular retaining collar at cell base
        add_hollow_ring_z(bm_base, (cx, cy, 0.17), 0.222, 0.192, 0.10, segs=20)
        # Mid structural clamping ring
        add_hollow_ring_z(bm_base, (cx, cy, 0.54), 0.214, 0.194, 0.045, segs=20)
    # Central tie-bar linking the 4 cell collars cleanly without an outer cage
    add_box(bm_base, (0.0, 0.0, 0.54), (0.50, 0.74, 0.040))
    create_part_mesh("Cap_BaseMount", bm_base, mat_iron, smooth=False, bevel_width=0.004, bevel_segments=1)

    # 2. 4 Exposed Matte Dark-Grey Cylindrical Pulse Capacitor Cells (#383C42) (Cap_Cells)
    bm_cells = bmesh.new()
    for cx, cy in cell_coords:
        add_cyl(bm_cells, (cx, cy, 0.56), 0.198, 0.198, 0.86, segs=22)
        add_cyl(bm_cells, (cx, cy, 1.01), 0.180, 0.160, 0.05, segs=22)
    create_part_mesh("Cap_Cells", bm_cells, mat_cap_grey, smooth=True)

    # 3. High-Voltage Orange Warning Rings (#D97724) around Exposed Cells (Cap_HVWarningRings)
    bm_orange = bmesh.new()
    for cx, cy in cell_coords:
        add_hollow_ring_z(bm_orange, (cx, cy, 0.74), 0.215, 0.194, 0.080, segs=22)
        add_hollow_ring_z(bm_orange, (cx, cy, 0.89), 0.212, 0.194, 0.036, segs=22)
    create_part_mesh("Cap_HVWarningRings", bm_orange, mat_hv_orange, smooth=True)

    # 4. Ceramic High-Voltage Umbrella Bushings (Cap_Bushings)
    bm_cer = bmesh.new()
    for cx, cy in cell_coords:
        add_cyl(bm_cer, (cx, cy, 1.12), 0.058, 0.046, 0.20, segs=14)
        for sz in (1.06, 1.11, 1.16):
            add_cyl(bm_cer, (cx, cy, sz), 0.088, 0.074, 0.026, segs=14)
    create_part_mesh("Cap_Bushings", bm_cer, mat_ceramic, smooth=True)

    # 5. Heavy Copper Busbar Bridge & Forward Turret Feed Conduits (Cap_CopperBus)
    bm_bus = bmesh.new()
    add_box(bm_bus, (-0.24, 0.0, 1.24), (0.065, 0.82, 0.036))
    add_box(bm_bus, (0.24, 0.0, 1.24), (0.065, 0.82, 0.036))
    add_box(bm_bus, (0.0, -0.34, 1.27), (0.56, 0.078, 0.038))
    add_cyl(bm_bus, (0.0, -0.68, 1.27), 0.048, 0.048, 0.68, segs=12, rot_euler=(math.pi * 0.5, 0.0, 0.0))
    create_part_mesh("Cap_CopperBus", bm_bus, mat_copper, smooth=False, bevel_width=0.003, bevel_segments=1)

    blend_path = os.path.join(PARTS_DIR, "capacitor_reactor.blend")
    bpy.ops.wm.save_as_mainfile(filepath=blend_path)
    print(f"[CapacitorReactor] Saved v3 (frameless) {blend_path}")

    render_part_preview((2.2, -2.4, 1.8), (0.0, 0.0, 0.60), os.path.join(PARTS_DIR, "preview_capacitor_reactor.png"))


if __name__ == "__main__":
    build_capacitor_reactor()
