# OSM geometry leaking over San Diego heroes

Method: offline (scripts alongside) over sandiego-heroes.bytes, sandiego-detail.bytes (850k tris, 467 parts), sandiego.bytes. Detail triangles grouped into buildings by shared vertices (across parts); hero footprint rasterised at 1 m; "leak" = surviving OSM triangle with a vertex/centroid on the hero footprint above 3 m.

## Cause
Clip() drops only triangles whose CENTROID is in the keep-out box. 96 OSM2World buildings were cut partially (box covers a corner/side), so the remaining part of the tower, podium or roof fan stays beside/over the hero. 15 of them are tall (>30 m): Pacific Hwy curved/North/South, Park Place, Marriott complex (45% cut, z113), Meridian (28% cut, z120), Horizons, Harbor Club (63%), Omni, Symphony, Pinnacle II, Gaylord. 183 triangles sat on hero footprints before; 6 FLSK boxes (One America x2, Horizons x2, Convention, NAS Hangar 8) overlapped 13-33% but survived the centroid test.
Not causes: keep-out rotation/size (boxes match hero meshes with a few m margin), second layers (none found), large roof tris (only as part of the partial buildings).

## Fix (VenueHeroes.cs, VenueProps.cs)
- ClipBuildings(): a building is dropped whole when >=12% of its triangles or >=20% of its roof area have their centroid in a keep-out. Called once before Clip().
- Covered(): FLSK box also covered when a keep-out covers >=20% of its footprint (polygon clip).
Result: 9,509 -> 11,813 detail tris removed (+2,304, 327 buildings total, 78 extra were partial tall ones); leaking tris on hero footprints 183 -> 10. Per hero before -> after: Hyatt Harbor 31->2, Seaport 15->2, Marriott N 18->0, S 12->0, Meridian 14->0 (6,800 m2 at 120 m), Pinnacle II 5->0, Symphony 5->0, Horizons N/S 2,6->0, Park Place and Pacific Hwy fixed, Cabrillo 48->4, Point Loma sheds, Wyndham, Hotel del, CAC ->0. Remaining: One America 2 tris (294 m2 podium pad z5-10, separate building, untouched), Hyatt 2 each (vertical wall slivers), Cabrillo 4 (walls).

## Keep-out observations (not changed)
- Meridian: OSM building spans y -88..-2 m of the hero frame, x -29..33; the hero slab (62x14) sits at its north edge. Whole OSM block is now removed, so the hero stands alone; check hero lat/lon/depth against a photo (hero probably needs to be deeper or recentred ~40 m south).
- Horizons, Park Place, Pinnacle II, Omni, Symphony OSM footprints extend 40-80 m past the hero box on one side (podiums); removed with the building now.
- Coronado Bridge and NAS East Wharf keep-outs are 1x1 (intentional); 57 OSM tris sit on the wharf deck footprint (z<10), not handled.
- No .py keep-out numbers changed; no rebake needed for this fix (pure runtime), the existing baked data is used as is.
