# Biosignals Lab data: sources and licences

Recorded before the first download (12 December 2026). All three sets are public, de-identified research data; none is patient data held by CareLoop. Licences were checked on each set's own page that day.

| Set | Source | Licence | Used for | Citation |
| --- | --- | --- | --- | --- |
| MIT-BIH Arrhythmia Database v1.0.0 (48 half-hour two-lead ECGs, 47 adults, 360 Hz, about 110,000 beats labelled by two cardiologists) | PhysioNet, `mitdb` | Open Data Commons Attribution License v1.0 | Abnormal-beat autoencoder: training on normal beats of DS1, evaluation on DS2; quality-gate false refusal rate | Moody GB, Mark RG. The impact of the MIT-BIH Arrhythmia Database. IEEE Eng Med Biol. 2001;20(3):45-50. Goldberger AL, et al. PhysioBank, PhysioToolkit, and PhysioNet. Circulation. 2000;101(23):e215-e220 |
| BIDMC PPG and Respiration Dataset v1.0.0 (53 eight-minute recordings from intensive care adults, PPG and ECG at 125 Hz, monitor heart rate at 1 Hz) | PhysioNet, `bidmc` | Open Data Commons Attribution License v1.0 | PPG heart rate against the bedside monitor (MSE, RMSE, MAE) | Pimentel MAF, et al. Towards a robust estimation of respiratory rate from pulse oximeters. IEEE Trans Biomed Eng. 2017;64(8):1914-1923 |
| UCI Human Activity Recognition Using Smartphones (30 volunteers, waist-worn phone, six activities, 561 features) | UCI Machine Learning Repository, dataset 240 | Creative Commons Attribution 4.0 International | Activity recognition | Anguita D, Ghio A, Oneto L, Parra X, Reyes-Ortiz JL. A public domain dataset for human activity recognition using smartphones. ESANN 2013 |

Notes for the model card:

- MIT-BIH is small (47 people) and from one hospital in 1975 to 1979; people aged 23 to 89, 25 men and 22 women. The inter-patient split of de Chazal et al. (2004) keeps every person in only one of training (DS1) or testing (DS2), so the test score is on people the model never saw. The four paced records are excluded.
- BIDMC patients are critically ill adults; a wrist wearable at home is noisier, so these errors are a best case for the signal processing, not a promise for a watch.
- UCI HAR uses a waist-worn phone, not a wrist device, and laboratory activities.
