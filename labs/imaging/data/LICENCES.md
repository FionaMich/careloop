# Imaging Lab data: sources and licences

Recorded before the first download (11 December 2026). All sets are public, de-identified research data; none is patient data held by CareLoop, and no synthetic persona is attached to any image except the three demo studies, which are labelled synthetic.

| Set | Mirror used | Licence | Used for | Citation |
| --- | --- | --- | --- | --- |
| Kermany et al. chest X-ray pneumonia (5,856 paediatric AP films, Guangzhou) | `hf-vision/chest-xray-pneumonia` on Hugging Face (parquet of the Mendeley Data release, version 2) | CC BY 4.0 | Classifier fine-tune, main evaluation, anomaly "normal" training set | Kermany DS, Goldbaum M, Cai W, et al. Identifying medical diagnoses and treatable diseases by image-based deep learning. Cell. 2018;172(5):1122-1131. doi:10.1016/j.cell.2018.02.010. Data: Mendeley Data, doi:10.17632/rscbjbr9sj.2 |
| Montgomery County CXR set (138 PA films with left and right lung masks) | `Famatsu123/montgomery-shenzhen-tuberculosis-cxr` on Hugging Face (NLM files redistributed unchanged) | Public; NLM asks for citation of the two papers below | U-Net training and test (masks), external validation (normal versus abnormal), quality-check fixtures | Jaeger S, Candemir S, Antani S, Wang YX, Lu PX, Thoma G. Two public chest X-ray datasets for computer-aided screening of pulmonary diseases. Quant Imaging Med Surg. 2014;4(6):475-477. doi:10.3978/j.issn.2223-4292.2014.11.20 |
| Shenzhen Hospital CXR set (662 PA films, TB versus normal) | same mirror | Public; citation as above | External validation (normal versus abnormal), anomaly external set | Jaeger S, Karargyris A, Candemir S, et al. Automatic tuberculosis screening using chest radiographs. IEEE Trans Med Imaging. 2014;33(2):233-245. doi:10.1109/TMI.2013.2284099 |
| Out-of-distribution set | generated here from the sets above (rotations, exposure, crops) plus a few public-domain non-medical photographs from `skimage.data` | as the sources | Safety-gate measurement | |

Why Hugging Face mirrors: on 11 December 2026 the NLM and Mendeley download links returned 403 to scripted downloads. The mirrors carry the original files; the `hf-vision` card states the CC BY 4.0 licence and the NLM mirror keeps the NLM folder layout and attribution.

Notes for the model cards: the Kermany set is paediatric (ages one to five) and has known label noise; Montgomery and Shenzhen are adult tuberculosis-screening sets whose abnormal label is tuberculosis, not pneumonia. External validation therefore measures "abnormal versus normal" transfer across age group and site, and is reported as such.
