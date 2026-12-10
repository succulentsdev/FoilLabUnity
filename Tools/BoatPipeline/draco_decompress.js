#!/usr/bin/env node
"use strict";

const fs = require("fs");
const path = require("path");

function usage() {
  console.error("Usage: node draco_decompress.js <input.glb> <output.glb> [gltf_pipeline_dir]");
  process.exit(2);
}

function decodeAttributeArray(decoderModule, decoder, dracoMesh, attr, componentType, numPoints, numComponents) {
  let dracoArr;
  let typedArr;
  let ok = false;

  if (componentType === 5120) {
    dracoArr = new decoderModule.DracoInt8Array();
    ok = decoder.GetAttributeInt8ForAllPoints(dracoMesh, attr, dracoArr);
    typedArr = new Int8Array(numPoints * numComponents);
  } else if (componentType === 5121) {
    dracoArr = new decoderModule.DracoUInt8Array();
    ok = decoder.GetAttributeUInt8ForAllPoints(dracoMesh, attr, dracoArr);
    typedArr = new Uint8Array(numPoints * numComponents);
  } else if (componentType === 5122) {
    dracoArr = new decoderModule.DracoInt16Array();
    ok = decoder.GetAttributeInt16ForAllPoints(dracoMesh, attr, dracoArr);
    typedArr = new Int16Array(numPoints * numComponents);
  } else if (componentType === 5123) {
    dracoArr = new decoderModule.DracoUInt16Array();
    ok = decoder.GetAttributeUInt16ForAllPoints(dracoMesh, attr, dracoArr);
    typedArr = new Uint16Array(numPoints * numComponents);
  } else if (componentType === 5125) {
    dracoArr = new decoderModule.DracoUInt32Array();
    ok = decoder.GetAttributeUInt32ForAllPoints(dracoMesh, attr, dracoArr);
    typedArr = new Uint32Array(numPoints * numComponents);
  } else {
    dracoArr = new decoderModule.DracoFloat32Array();
    ok = decoder.GetAttributeFloatForAllPoints(dracoMesh, attr, dracoArr);
    typedArr = new Float32Array(numPoints * numComponents);
  }

  if (!ok) {
    decoderModule.destroy(dracoArr);
    throw new Error(`Draco GetAttribute* failed for componentType=${componentType}`);
  }

  const total = numPoints * numComponents;
  const min = new Array(numComponents).fill(Number.POSITIVE_INFINITY);
  const max = new Array(numComponents).fill(Number.NEGATIVE_INFINITY);
  for (let i = 0; i < total; ++i) {
    const v = dracoArr.GetValue(i);
    typedArr[i] = v;
    const c = i % numComponents;
    if (v < min[c]) min[c] = v;
    if (v > max[c]) max[c] = v;
  }

  decoderModule.destroy(dracoArr);
  return { typedArr, min, max };
}

async function main() {
  const args = process.argv.slice(2);
  if (args.length < 2) {
    usage();
  }
  const inPath = path.resolve(args[0]);
  const outPath = path.resolve(args[1]);
  const gpDir = args[2]
    ? path.resolve(args[2])
    : path.dirname(require.resolve("gltf-pipeline/package.json"));

  const processGlb = require(path.join(gpDir, "lib/processGlb"));
  const addBuffer = require(path.join(gpDir, "lib/addBuffer"));
  const removeExtension = require(path.join(gpDir, "lib/removeExtension"));
  const numberOfComponentsForType = require(path.join(gpDir, "lib/numberOfComponentsForType"));
  const draco3d = require(require.resolve("draco3d", { paths: [gpDir] }));

  async function decompressDracoStage(gltf) {
    const meshes = gltf.meshes || [];
    const hasDraco = meshes.some((m) =>
      (m.primitives || []).some((p) => p.extensions && p.extensions.KHR_draco_mesh_compression)
    );
    if (!hasDraco) {
      return gltf;
    }

    const decoderModule = await draco3d.createDecoderModule({});
    gltf.accessors = gltf.accessors || [];
    gltf.bufferViews = gltf.bufferViews || [];
    gltf.buffers = gltf.buffers || [];

    for (const mesh of meshes) {
      for (const primitive of mesh.primitives || []) {
        const dracoExt = primitive.extensions && primitive.extensions.KHR_draco_mesh_compression;
        if (!dracoExt) {
          continue;
        }

        const bv = gltf.bufferViews[dracoExt.bufferView];
        const bufSource = gltf.buffers[bv.buffer].extras._pipeline.source;
        const offset = bv.byteOffset || 0;
        const slice = bufSource.subarray(offset, offset + bv.byteLength);
        const bytes = new Uint8Array(slice.length);
        bytes.set(slice);

        const decoder = new decoderModule.Decoder();
        const dracoBuf = new decoderModule.DecoderBuffer();
        dracoBuf.Init(bytes, bytes.length);

        const geomType = decoder.GetEncodedGeometryType(dracoBuf);
        if (geomType !== decoderModule.TRIANGULAR_MESH) {
          decoderModule.destroy(dracoBuf);
          decoderModule.destroy(decoder);
          throw new Error("Draco primitive is not a triangular mesh");
        }

        const dracoMesh = new decoderModule.Mesh();
        const status = decoder.DecodeBufferToMesh(dracoBuf, dracoMesh);
        decoderModule.destroy(dracoBuf);
        if (!status.ok() || dracoMesh.ptr === 0) {
          decoderModule.destroy(dracoMesh);
          decoderModule.destroy(decoder);
          throw new Error(`Draco decode error: ${status.error_msg()}`);
        }

        const numPoints = dracoMesh.num_points();
        const numFaces = dracoMesh.num_faces();

        // Always push NEW accessors so shared accessors (e.g. mirrored foils) are never corrupted.
        if (primitive.indices !== undefined) {
          const useUint32 = numPoints > 65535;
          const idxArr = useUint32 ? new Uint32Array(numFaces * 3) : new Uint16Array(numFaces * 3);
          const ia = new decoderModule.DracoInt32Array();
          for (let f = 0; f < numFaces; ++f) {
            decoder.GetFaceFromMesh(dracoMesh, f, ia);
            const base = f * 3;
            idxArr[base] = ia.GetValue(0);
            idxArr[base + 1] = ia.GetValue(1);
            idxArr[base + 2] = ia.GetValue(2);
          }
          decoderModule.destroy(ia);

          const idxBv = addBuffer(gltf, Buffer.from(idxArr.buffer, idxArr.byteOffset, idxArr.byteLength));
          const newIdxAccIndex = gltf.accessors.length;
          gltf.accessors.push({
            bufferView: idxBv,
            byteOffset: 0,
            componentType: useUint32 ? 5125 : 5123,
            count: numFaces * 3,
            type: "SCALAR",
          });
          primitive.indices = newIdxAccIndex;
        }

        const dracoAttrs = dracoExt.attributes || {};
        for (const [semantic, uniqueId] of Object.entries(dracoAttrs)) {
          const origIdx = primitive.attributes && primitive.attributes[semantic];
          if (origIdx === undefined) {
            continue;
          }
          const origAcc = gltf.accessors[origIdx];
          const numComponents = numberOfComponentsForType(origAcc.type);
          const attr = decoder.GetAttributeByUniqueId(dracoMesh, uniqueId);
          if (!attr || attr.ptr === 0) {
            throw new Error(`Missing Draco attribute id=${uniqueId} for ${semantic}`);
          }

          const { typedArr, min, max } = decodeAttributeArray(
            decoderModule,
            decoder,
            dracoMesh,
            attr,
            origAcc.componentType || 5126,
            numPoints,
            numComponents
          );

          const attrBv = addBuffer(gltf, Buffer.from(typedArr.buffer, typedArr.byteOffset, typedArr.byteLength));
          const newAcc = {
            bufferView: attrBv,
            byteOffset: 0,
            componentType: origAcc.componentType || 5126,
            count: numPoints,
            type: origAcc.type,
          };
          if (origAcc.normalized) {
            newAcc.normalized = true;
          }
          if (semantic === "POSITION" && numPoints > 0) {
            newAcc.min = min;
            newAcc.max = max;
          }
          const newAccIndex = gltf.accessors.length;
          gltf.accessors.push(newAcc);
          primitive.attributes[semantic] = newAccIndex;
        }

        decoderModule.destroy(dracoMesh);
        decoderModule.destroy(decoder);
      }
    }

    removeExtension(gltf, "KHR_draco_mesh_compression");
    return gltf;
  }

  const glbBuf = fs.readFileSync(inPath);
  const res = await processGlb(glbBuf, { customStages: [decompressDracoStage], keepUnusedElements: true });
  fs.mkdirSync(path.dirname(outPath), { recursive: true });
  fs.writeFileSync(outPath, res.glb);
}

main().catch((err) => {
  console.error(err && err.stack ? err.stack : String(err));
  process.exit(1);
});
