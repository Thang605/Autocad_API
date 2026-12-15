---
name: civil3d-subassembly-pkt
description: Use when a Civil 3D request asks to create a ditch, gutter, curb, or other corridor component from a section image. Produces a parametric SAC/PKT Subassembly for Assembly/Corridor instead of drawing 2D polylines.
---

# Civil 3D Subassembly PKT

## Interpret the request

- Treat “vẽ cắt ngang rãnh cho Civil 3D” as a **Subassembly for Assembly/Corridor** unless the user explicitly asks for drafting only.
- Preserve the requested attachment point and direction. For the approved ditch workflow, the origin is the **left outside edge**, with geometry built toward the right; never silently move the origin to the centerline or inner edge.
- Convert section dimensions to drawing units before authoring. For the reference ditch: bottom `0.50 m`, opening `2.50 m`, depth `1.00 m`, side slopes `1:1`, concrete lining `0.10 m` when that lining is shown or requested.

## Reuse the project workflow

1. Search the project for an existing SAC/PKT builder before creating a new format.
2. Prefer the established `Subassembly Composer 2027` workflow and `PktFileAccess.CreatePktFile` packaging.
3. Reuse the project import path:
   - `ImportSACSubassembly(...)`
   - `Assembly.AddSubassembly(...)`
   - `MyFirstProject/Commands/CTC/ThuVienSubassembly/`
4. Keep the geometry parametric. At minimum expose `B_day`, `H_ranh`, `M_taluy`, `D_BT`, and the concrete Shape code/material name.
5. Use metric meters and validate both `INSUNITS` and Civil 3D Drawing Settings before importing into a drawing. Do not change security settings or trusted paths to make a package load.

## Geometry convention

For a left-outside origin and rightward build direction, model the finished profile as:

- origin `(0, 0)`;
- left opening transition by the lining thickness measured along the 1:1 slope;
- left slope down to the ditch bottom;
- bottom width `B_day`;
- right slope back up;
- right opening transition and outer edge.

Use point, link, and shape codes that make corridor targeting and material/property-set mapping explicit. Keep concrete lining and any bedding as separate Shapes when the drawing requires them.

## Verification gate

Do not report success until all applicable checks pass:

1. The PKT can be opened/read by the installed SAC/Civil 3D version.
2. The package contains the expected XAML, catalog metadata, preview, and code data.
3. A test run produces the expected point/link/shape counts with zero SAC geometry errors.
4. The origin, side direction, depth, bottom width, opening width, slope, and lining thickness match the supplied section.
5. When importing into Civil 3D, verify the created Subassembly is attached to the intended Assembly. Do not claim Corridor rebuild or target assignment unless those actions were actually performed.

If the SAC workflow crashes, returns `StackOverflowException`, or otherwise fails verification, report the package as **not yet verified** and do not present it as production-ready.
