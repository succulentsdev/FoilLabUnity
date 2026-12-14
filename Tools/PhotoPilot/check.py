from pathlib import Path
import re,sys,statistics
from PIL import Image
import numpy as np
for v in ["sandiego","cda"]:
    root=Path(sys.argv[1])/v
    log=(root/"unity.log").read_text(errors="replace")
    print(v, re.findall("PhotoPilot sky (.*)",log))
    assert log.count("matched 1 renderers")==3
    for a in ["38","3","4"]:
        for i in range(3):
            ims=[np.asarray(Image.open(root/a/f"{p}{i}.png").convert("RGB")) for p in ["look","photo"]]
            assert all(im.shape==(1080,1920,3) and im.std()>3 for im in ims)
            assert np.any(ims[0]!=ims[1])
    rows=re.findall(r"ShotTool perf (look|photo)\d.png: render ([\d.]+) ms, batches \d+, draw calls (\d+)",log)
    for p in ["look","photo"]:
        group=[(float(ms),int(dc)) for k,ms,dc in rows if k==p]
        assert len(group)==9
        print(p,"median editor ms",statistics.median(t for t,c in group),"draws",[c for t,c in group])
    print("Exceptions",set(re.findall(r"^(\w+Exception):",log,re.M)))
