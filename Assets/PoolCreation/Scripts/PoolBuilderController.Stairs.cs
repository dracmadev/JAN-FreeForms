using UnityEngine;
using UnityEngine.Events;

namespace PoolCreator
{
    /// <summary>
    /// Escaleras de obra: API pública para la UI (botones, sliders, desplegable) y tiradores de
    /// inicio/fin arrastrables sobre el perímetro (más, en las de curva libre, los dos puntos de
    /// control de la curva). La geometría la hace PoolStairsGenerator.
    /// </summary>
    public partial class PoolBuilderController
    {
        [Header("Escalera de obra: tiradores")]
        [Tooltip("Diámetro (m) de las bolas que marcan el inicio y el fin de la escalera en modo edición de escalera.")]
        public float stairsHandleSize = 0.2f;
        [Tooltip("Opcional: material del tirador de INICIO. Si se deja vacío, se usa el material de punto seleccionado del pointPrefab.")]
        public Material stairsStartHandleMaterial;
        [Tooltip("Opcional: material del tirador de FIN. Si se deja vacío, se usa el material normal del pointPrefab.")]
        public Material stairsEndHandleMaterial;

        [Tooltip("Diámetro (m) de las bolas de los puntos de control de la curva (escalera de curva libre).")]
        public float stairsCurveHandleSize = 0.15f;
        [Tooltip("Grosor (m) de las líneas que unen inicio, puntos de control y fin en la escalera de curva libre.")]
        public float stairsCurveLineWidth = 0.02f;

        [Header("Escalera de obra: más eventos (para UI)")]
        [Tooltip("Se invoca con la largada (m) cuando cambia por código o con los tiradores. Apúntalo a Slider.SetValueWithoutNotify del slider de largada.")]
        public UnityEvent<float> onStairsLengthChanged;
        [Tooltip("Se invoca con el estilo de esquina (0 recta, 1 redondeada, 2 diagonal) cuando lo cambia un preset. Apúntalo a TMP_Dropdown.SetValueWithoutNotify.")]
        public UnityEvent<int> onStairsCornerStyleChanged;
        [Tooltip("Se invoca con el número de peldaños cuando cambia por código (botón Auto, presets). Apúntalo a Slider.SetValueWithoutNotify del slider de peldaños.")]
        public UnityEvent<float> onStairsStepCountChanged;
        [Tooltip("Se invoca con el texto de la altura de peldaño resultante (\"Height: 18 cm\", en naranja si sale del rango cómodo). Apúntalo a TMP_Text.text.")]
        public UnityEvent<string> onStairsRiserTextChanged;

        [Header("Escalera de obra: presets")]
        [Tooltip("Largada (m) del preset \"Straight\" (recta en un lado, centrada en el lado).")]
        public float stairsPresetStraightLength = 2f;
        [Tooltip("Presets Diagonal / Semicircle: ancho mínimo (m) del peldaño de arriba; si no llega, la escalera se alarga.")]
        public float stairsMinTopStepWidth = 1f;
        [Tooltip("Presets Diagonal / Semicircle: fondo mínimo (m) del peldaño de arriba, medido desde la pared.")]
        public float stairsMinTopStepDepth = 0.45f;
        [Tooltip("Largada (m) del preset \"Corner\" (centrada en el punto seleccionado, abarca los dos lados de la esquina).")]
        public float stairsPresetCornerLength = 4f;
        [Tooltip("Largada (m, por la pared) del preset \"Diagonal\" de curva libre: de un lado de la esquina al otro.")]
        public float stairsPresetDiagonalLength = 3f;
        [Tooltip("Ancho (m, por la pared) del preset \"Semicircle\" de curva libre.")]
        public float stairsPresetArcLength = 2.4f;

        bool _stairsEditing;
        Transform _stairsStartHandle, _stairsEndHandle, _stairsCtrl1Handle, _stairsCtrl2Handle;
        LineRenderer _stairsCurveLine;
        int _draggingStairsHandle = -1; // -1 nada, 0 inicio, 1 fin, 2 y 3 puntos de control de la curva

        bool CanEditStairs => _mode == Mode.Editing && _points.Count >= 3;
        bool HasStairs => stairsGenerator != null && stairsGenerator.HasStairs;
        StairsDefinition ActiveStairs => stairsGenerator != null ? stairsGenerator.Active : null;

        // ---------- Creación / borrado ----------

        /// <summary>Crea el GameObject de la escalera si no hay ninguno asignado.</summary>
        PoolStairsGenerator EnsureStairsGenerator()
        {
            if (stairsGenerator != null) return stairsGenerator;

            var go = new GameObject("PoolStairs");
            if (meshGenerator != null) go.layer = meshGenerator.gameObject.layer;
            go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            var poolRenderer = meshGenerator != null ? meshGenerator.GetComponent<MeshRenderer>() : null;
            if (poolRenderer != null) mr.sharedMaterial = poolRenderer.sharedMaterial;
            stairsGenerator = go.AddComponent<PoolStairsGenerator>();
            return stairsGenerator;
        }

        /// <summary>Devuelve la escalera activa, creándola si no existe (y avisando a la UI).</summary>
        StairsDefinition EnsureActiveStairs()
        {
            var gen = EnsureStairsGenerator();
            if (gen.Active != null) return gen.Active;
            gen.Add(new StairsDefinition());
            RebuildMesh(); // para que el generador conozca el contorno antes de colocarla
            onStairsChanged?.Invoke(true);
            return gen.Active;
        }

        int SelectedPointIndex => _selected.Count > 0 ? _points.IndexOf(_selected[0]) : -1;

        /// <summary>
        /// Botón "Añadir escalera": con un punto seleccionado crea una escalera de esquina centrada en
        /// él; sin selección, una recta en el primer lado. Si ya hay una, no hace nada (usa los presets).
        /// </summary>
        public void AddStairs()
        {
            if (!CanEditStairs || HasStairs) return;
            if (SelectedPointIndex >= 0) StairsPresetCorner();
            else StairsPresetStraight();
        }

        /// <summary>Quita la escalera activa.</summary>
        public void RemoveStairs()
        {
            if (!HasStairs) return;
            stairsGenerator.RemoveActive();
            stairsGenerator.Rebuild();
            RefreshStairsHandles();
            if (!stairsGenerator.HasStairs) onStairsChanged?.Invoke(false);
        }

        /// <summary>Añade la escalera si no la hay y la quita si ya la hay (un único botón).</summary>
        public void ToggleStairs()
        {
            if (HasStairs) RemoveStairs();
            else AddStairs();
        }

        void ClearAllStairs()
        {
            _draggingStairsHandle = -1;
            if (stairsGenerator == null) return;
            bool had = stairsGenerator.HasStairs;
            stairsGenerator.RemoveAll();
            stairsGenerator.Clear();
            RefreshStairsHandles();
            if (had) onStairsChanged?.Invoke(false);
        }

        // ---------- Presets (solo rellenan la definición: curva guía + estilo) ----------

        /// <summary>Preset "Straight": recta en un lado, centrada en el lado que sale del punto seleccionado (o del primero). Esquinas rectas.</summary>
        public void StairsPresetStraight()
        {
            if (!CanEditStairs) return;
            var d = EnsureActiveStairs();
            var gen = stairsGenerator;
            int i = Mathf.Max(0, SelectedPointIndex);
            float a = gen.ParamToArcPublic(i);
            float sideLen = gen.ArcBetween(i, i + 1);
            float L = Mathf.Min(stairsPresetStraightLength, Mathf.Max(gen.minLength, sideLen * 0.9f));
            gen.SetSpan(d, a + sideLen * 0.5f - L * 0.5f, L);
            d.mode = StairsGuideMode.Wall;
            d.cornerStyle = StairsCornerStyle.Straight;
            AfterStairsPreset();
        }

        /// <summary>Preset "Whole side": cubre el lado entero desde el punto seleccionado (o el primero) hasta el siguiente.</summary>
        public void StairsPresetWholeSide()
        {
            if (!CanEditStairs) return;
            var d = EnsureActiveStairs();
            stairsGenerator.FitToSide(d, Mathf.Max(0, SelectedPointIndex));
            d.mode = StairsGuideMode.Wall;
            AfterStairsPreset();
        }

        /// <summary>Preset "Corner": centrada en el punto seleccionado (o el primero), abarcando los dos lados. Esquina redondeada.</summary>
        public void StairsPresetCorner()
        {
            if (!CanEditStairs) return;
            var d = EnsureActiveStairs();
            stairsGenerator.CenterOnParam(d, Mathf.Max(0, SelectedPointIndex), stairsPresetCornerLength);
            d.mode = StairsGuideMode.Wall;
            d.cornerStyle = StairsCornerStyle.Rounded;
            AfterStairsPreset();
        }

        /// <summary>
        /// Preset "Diagonal" (curva libre): el último peldaño es una recta que corta la esquina del punto
        /// seleccionado (o del primero), de un lado al otro. Los demás peldaños, paralelos hacia la esquina.
        /// La curva se puede doblar luego con sus dos puntos de control.
        /// </summary>
        public void StairsPresetDiagonal()
        {
            if (!CanEditStairs) return;
            var d = EnsureActiveStairs();
            var gen = stairsGenerator;
            int i = Mathf.Max(0, SelectedPointIndex);
            d.mode = StairsGuideMode.FreeCurve;
            PoolStairsGenerator.SetFreeCurveShape(d, PoolStairsGenerator.FreeCurveStraight[0], PoolStairsGenerator.FreeCurveStraight[1]);
            // Cada mitad, como mucho el 90% del lado que le toca (no pasar a la esquina siguiente).
            float maxL = 2f * 0.9f * Mathf.Min(gen.ArcBetween(i - 1, i), gen.ArcBetween(i, i + 1));
            GrowFreePresetUntilTopStepFits(d, L => gen.CenterOnParam(d, i, L), stairsPresetDiagonalLength, maxL);
            AfterStairsPreset();
        }

        /// <summary>
        /// Preset "Semicircle" (curva libre): peldaños en semicírculo, centrados en el lado que sale del
        /// punto seleccionado (o del primero). La curva se puede deformar con sus dos puntos de control.
        /// </summary>
        public void StairsPresetArc()
        {
            if (!CanEditStairs) return;
            var d = EnsureActiveStairs();
            var gen = stairsGenerator;
            int i = Mathf.Max(0, SelectedPointIndex);
            float a = gen.ParamToArcPublic(i);
            float sideLen = gen.ArcBetween(i, i + 1);
            d.mode = StairsGuideMode.FreeCurve;
            PoolStairsGenerator.SetFreeCurveShape(d, PoolStairsGenerator.FreeCurveArc[0], PoolStairsGenerator.FreeCurveArc[1]);
            GrowFreePresetUntilTopStepFits(d, L => gen.SetSpan(d, a + sideLen * 0.5f - L * 0.5f, L),
                stairsPresetArcLength, sideLen * 0.9f);
            AfterStairsPreset();
        }

        /// <summary>
        /// Presets de curva libre: parte del largo por defecto y lo va alargando (hasta maxL) hasta que el
        /// peldaño de arriba, que es el más pequeño, tenga al menos stairsMinTopStepWidth de ancho y
        /// stairsMinTopStepDepth de fondo con los peldaños y la huella actuales.
        /// </summary>
        void GrowFreePresetUntilTopStepFits(StairsDefinition d, System.Action<float> place, float startL, float maxL)
        {
            var gen = stairsGenerator;
            maxL = Mathf.Min(maxL, gen.MaxLength);
            float L = Mathf.Max(gen.minLength, Mathf.Min(startL, maxL));
            const float step = 0.1f;
            while (true)
            {
                place(L);
                gen.FreeTopStepSize(d, out float w, out float depth);
                if ((w >= stairsMinTopStepWidth && depth >= stairsMinTopStepDepth) || L + step > maxL) break;
                L += step;
            }
        }

        void AfterStairsPreset()
        {
            stairsGenerator.Rebuild();
            RefreshStairsHandles();
            NotifyStairsSpan();
            var d = ActiveStairs;
            if (d != null) onStairsCornerStyleChanged?.Invoke((int)d.cornerStyle);
            NotifyStairsProfile();
        }

        void NotifyStairsSpan()
        {
            var d = ActiveStairs;
            if (d == null) return;
            onStairsPositionChanged?.Invoke(stairsGenerator.GetStartFraction(d));
            onStairsMaxLengthChanged?.Invoke(stairsGenerator.MaxLength);
            onStairsLengthChanged?.Invoke(stairsGenerator.GetLength(d));
        }

        // ---------- Ajustes de la escalera activa (sliders / desplegable) ----------

        /// <summary>Largada en metros, siguiendo la pared (mantiene el inicio).</summary>
        public void SetStairsLength(float meters)
        {
            var d = ActiveStairs; if (d == null) return;
            stairsGenerator.SetLength(d, meters);
            stairsGenerator.Rebuild();
            RefreshStairsHandles();
        }

        /// <summary>Mueve la escalera entera: dónde empieza, como fracción 0..1 del perímetro.</summary>
        public void SetStairsPosition(float fraction01)
        {
            var d = ActiveStairs; if (d == null) return;
            stairsGenerator.SetStartFraction(d, fraction01);
            stairsGenerator.Rebuild();
            RefreshStairsHandles();
        }

        /// <summary>Centra la escalera (misma largada) en el punto seleccionado.</summary>
        public void CenterStairsOnSelectedPoint()
        {
            var d = ActiveStairs; if (d == null || SelectedPointIndex < 0) return;
            stairsGenerator.CenterOnParam(d, SelectedPointIndex, stairsGenerator.GetLength(d));
            stairsGenerator.Rebuild();
            RefreshStairsHandles();
            NotifyStairsSpan();
        }

        /// <summary>
        /// Al tocar un punto de la piscina en modo escaleras: centra la escalera activa en él
        /// conservando su largo y su tipo (pared o curva libre); si aún no hay escalera, la crea.
        /// </summary>
        void PlaceStairsAtSelectedPoint()
        {
            if (!CanEditStairs || SelectedPointIndex < 0) return;
            if (HasStairs) CenterStairsOnSelectedPoint();
            else AddStairs();
        }

        /// <summary>
        /// Toque en modo escaleras: si cae cerca de un lado de la piscina (dentro de
        /// handleTapRadiusPixels en pantalla), centra la escalera activa en ese punto del perímetro
        /// conservando su largo y su tipo. Si aún no hay escalera, crea una recta en ese lado.
        /// Devuelve false si el toque no estaba cerca del borde.
        /// </summary>
        bool TryPlaceStairsOnEdge(Vector2 screenPos)
        {
            if (!CanEditStairs) return false;
            if (!RaycastGround(screenPos, out var world)) return false;

            if (stairsGenerator == null) { EnsureStairsGenerator(); RebuildMesh(); } // necesita el contorno para proyectar
            var gen = stairsGenerator;
            float u = gen.ProjectToParam(world);
            Vector3 sp = arCamera.WorldToScreenPoint(gen.ParamToWorld(u));
            if (sp.z < 0f || Vector2.Distance(sp, screenPos) > handleTapRadiusPixels) return false;

            DeselectAll();
            float L;
            if (!HasStairs)
            {
                StairsPresetStraight();
                int side = Mathf.FloorToInt(u);
                float sideLen = gen.ArcBetween(side, side + 1);
                L = Mathf.Min(stairsPresetStraightLength, Mathf.Max(gen.minLength, sideLen * 0.9f));
            }
            else L = gen.GetLength(ActiveStairs);

            gen.CenterOnParam(ActiveStairs, u, L);
            gen.Rebuild();
            RefreshStairsHandles();
            NotifyStairsSpan();
            return true;
        }

        /// <summary>Estilo de esquina: 0 recta, 1 redondeada, 2 diagonal (TMP_Dropdown.onValueChanged).</summary>
        public void SetStairsCornerStyle(int style)
        {
            var d = ActiveStairs; if (d == null) return;
            d.cornerStyle = (StairsCornerStyle)Mathf.Clamp(style, 0, 2);
            stairsGenerator.Rebuild();
        }

        /// <summary>Número de peldaños (slider con Whole Numbers). Si no caben en la profundidad, se recortan solos.</summary>
        public void SetStairsStepCount(float count)
        {
            var d = ActiveStairs; if (d == null) return;
            d.profile.stepCount = Mathf.Max(1, Mathf.RoundToInt(count));
            stairsGenerator.Rebuild();
            NotifyStairsProfile();
        }

        /// <summary>Fondo de cada peldaño (huella), en metros.</summary>
        public void SetStairsTreadDepth(float meters)
        {
            var d = ActiveStairs; if (d == null) return;
            d.profile.treadDepth = Mathf.Max(0.05f, meters);
            stairsGenerator.Rebuild();
        }

        /// <summary>
        /// Botón "Auto": elige el número de peldaños cuya altura (profundidad / (peldaños + 1)) se acerca
        /// más a stairsGenerator.targetRiserHeight (unos 18 cm).
        /// </summary>
        public void StairsAutoSteps()
        {
            var d = ActiveStairs; if (d == null) return;
            d.profile.stepCount = stairsGenerator.AutoStepCount();
            stairsGenerator.Rebuild();
            NotifyStairsProfile();
        }

        /// <summary>Avisa a la UI del número de peldaños y de la altura resultante.</summary>
        void NotifyStairsProfile()
        {
            var d = ActiveStairs;
            if (d == null) return;
            onStairsStepCountChanged?.Invoke(d.profile.stepCount);
            float h = stairsGenerator.RiserHeightOf(d);
            string text = "Height: " + Mathf.RoundToInt(h * 100f) + " cm";
            if (!stairsGenerator.IsRiserComfortable(h)) text = "<color=#FFA500>" + text + "</color>";
            onStairsRiserTextChanged?.Invoke(text);
        }

        // ---------- Tiradores de inicio / fin ----------

        /// <summary>
        /// Activa/desactiva la edición de escalera: muestra los tiradores y les da prioridad al tocar.
        /// La llama UIController al entrar y salir del panel de escalera.
        /// </summary>
        public void SetStairsEditing(bool editing)
        {
            _stairsEditing = editing;
            if (!editing) _draggingStairsHandle = -1;
            RefreshStairsHandles();
        }

        bool StairsHandlesActive => _stairsEditing && _mode == Mode.Editing && HasStairs;
        bool StairsCurveHandlesActive => StairsHandlesActive && ActiveStairs.mode == StairsGuideMode.FreeCurve;

        void RefreshStairsHandles()
        {
            bool show = StairsHandlesActive && (stairsGenerator == null || stairsGenerator.gameObject.activeInHierarchy);
            if (show)
            {
                if (_stairsStartHandle == null) _stairsStartHandle = CreateStairsHandle("StairsStartHandle", true);
                if (_stairsEndHandle == null) _stairsEndHandle = CreateStairsHandle("StairsEndHandle", false);
                var d = ActiveStairs;
                _stairsStartHandle.position = stairsGenerator.ParamToWorld(d.startParam);
                _stairsEndHandle.position = stairsGenerator.ParamToWorld(d.endParam);
                _stairsStartHandle.localScale = _stairsEndHandle.localScale = Vector3.one * stairsHandleSize;
            }
            if (_stairsStartHandle != null) _stairsStartHandle.gameObject.SetActive(show);
            if (_stairsEndHandle != null) _stairsEndHandle.gameObject.SetActive(show);

            // Curva libre: dos puntos de control y el polígono de control (inicio - c1 - c2 - fin).
            bool curve = show && StairsCurveHandlesActive;
            if (curve)
            {
                if (_stairsCtrl1Handle == null) _stairsCtrl1Handle = CreateStairsHandle("StairsCurveHandle1", false);
                if (_stairsCtrl2Handle == null) _stairsCtrl2Handle = CreateStairsHandle("StairsCurveHandle2", false);
                if (_stairsCurveLine == null) _stairsCurveLine = CreateStairsCurveLine();
                var d = ActiveStairs;
                _stairsCtrl1Handle.position = stairsGenerator.FreeControlWorld(d, 0);
                _stairsCtrl2Handle.position = stairsGenerator.FreeControlWorld(d, 1);
                _stairsCtrl1Handle.localScale = _stairsCtrl2Handle.localScale = Vector3.one * stairsCurveHandleSize;
                _stairsCurveLine.widthMultiplier = stairsCurveLineWidth;
                _stairsCurveLine.SetPosition(0, _stairsStartHandle.position);
                _stairsCurveLine.SetPosition(1, _stairsCtrl1Handle.position);
                _stairsCurveLine.SetPosition(2, _stairsCtrl2Handle.position);
                _stairsCurveLine.SetPosition(3, _stairsEndHandle.position);
            }
            if (_stairsCtrl1Handle != null) _stairsCtrl1Handle.gameObject.SetActive(curve);
            if (_stairsCtrl2Handle != null) _stairsCtrl2Handle.gameObject.SetActive(curve);
            if (_stairsCurveLine != null) _stairsCurveLine.gameObject.SetActive(curve);
        }

        LineRenderer CreateStairsCurveLine()
        {
            var go = new GameObject("StairsCurveLine");
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = 4;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            Material mat = stairsEndHandleMaterial;
            if (mat == null && pointPrefab != null)
            {
                var pp = pointPrefab.GetComponent<PoolPoint>();
                if (pp != null) mat = pp.normalMaterial;
            }
            if (mat != null) lr.sharedMaterial = mat;
            return lr;
        }

        Transform CreateStairsHandle(string handleName, bool isStart)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = handleName;
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            Material mat = isStart ? stairsStartHandleMaterial : stairsEndHandleMaterial;
            if (mat == null && pointPrefab != null)
            {
                var pp = pointPrefab.GetComponent<PoolPoint>();
                if (pp != null) mat = isStart ? pp.selectedMaterial : pp.normalMaterial;
            }
            if (mat != null) go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go.transform;
        }

        /// <summary>Si el toque cae sobre un tirador, empieza a arrastrarlo.</summary>
        bool TryBeginStairsHandleDrag(Vector2 screenPos)
        {
            if (!StairsHandlesActive || _stairsStartHandle == null) return false;
            float best = handleTapRadiusPixels;
            int hit = -1;
            Transform[] hs = { _stairsStartHandle, _stairsEndHandle, _stairsCtrl1Handle, _stairsCtrl2Handle };
            int count = StairsCurveHandlesActive && _stairsCtrl1Handle != null ? 4 : 2;
            for (int i = 0; i < count; i++)
            {
                Vector3 sp = arCamera.WorldToScreenPoint(hs[i].position);
                if (sp.z < 0f) continue;
                float dist = Vector2.Distance(sp, screenPos);
                if (dist <= best) { best = dist; hit = i; }
            }
            _draggingStairsHandle = hit;
            return hit >= 0;
        }

        /// <summary>Arrastre de un tirador: lo proyecta sobre el perímetro. Devuelve true mientras se arrastra.</summary>
        bool UpdateStairsHandleDrag()
        {
            if (_draggingStairsHandle < 0) return false;
            if (PointerUp() || !StairsHandlesActive) { _draggingStairsHandle = -1; return true; }
            if (!PointerHeld(out var screenPos)) return true;
            if (!RaycastGround(screenPos, out var world)) return true;

            var d = ActiveStairs;
            var gen = stairsGenerator;
            if (_draggingStairsHandle >= 2)
            {
                // Punto de control de la curva: se mueve libre por el plano.
                gen.SetFreeControlWorld(d, _draggingStairsHandle - 2, world);
                gen.Rebuild();
                RefreshStairsHandles();
                return true;
            }
            float u = gen.ProjectToParam(world);
            float startP = _draggingStairsHandle == 0 ? u : d.startParam;
            float endP = _draggingStairsHandle == 1 ? u : d.endParam;
            float len = gen.ArcBetween(startP, endP);
            if (len < gen.minLength || len > gen.MaxLength) return true; // no dejar que se crucen

            d.startParam = startP;
            d.endParam = endP;
            gen.FitFreeCurve(d); // que la curva no se salga de los límites al cambiar la cuerda
            gen.Rebuild();
            RefreshStairsHandles();
            NotifyStairsSpan();
            return true;
        }

        // ---------- Presets de piscina ----------

        void LoadStairsFromPreset(PoolPreset preset)
        {
            if (!preset.stairs.hasStairs) return;
            var gen = EnsureStairsGenerator();
            gen.RemoveAll();
            var d = gen.Add(new StairsDefinition
            {
                mode = preset.stairs.mode,
                startParam = preset.stairs.startParam,
                endParam = preset.stairs.endParam,
                cornerStyle = preset.stairs.cornerStyle,
                cornerSize = preset.stairs.cornerSize > 0f ? preset.stairs.cornerSize : 0.15f,
            });
            d.profile.stepCount = Mathf.Max(1, preset.stairs.stepCount);
            if (preset.stairs.treadDepth > 0f) d.profile.treadDepth = preset.stairs.treadDepth;
            if (d.mode == StairsGuideMode.FreeCurve)
                PoolStairsGenerator.SetFreeCurveShape(d, preset.stairs.curveControl1, preset.stairs.curveControl2);
            RebuildMesh();
            // Presets antiguos: solo guardaban inicio + largada.
            if (Mathf.Approximately(d.startParam, d.endParam) && preset.stairs.length > 0f)
            {
                gen.SetLength(d, preset.stairs.length);
                gen.Rebuild();
            }
            onStairsChanged?.Invoke(true);
            onStairsCornerStyleChanged?.Invoke((int)d.cornerStyle);
            NotifyStairsSpan();
        }

        void SaveStairsToPreset(PoolPreset preset)
        {
            var d = ActiveStairs;
            if (d == null) return;
            preset.stairs = new PoolPreset.StairsData
            {
                hasStairs = true,
                mode = d.mode,
                startParam = d.startParam,
                endParam = d.endParam,
                length = stairsGenerator.GetLength(d),
                cornerStyle = d.cornerStyle,
                cornerSize = d.cornerSize,
                stepCount = d.profile.stepCount,
                riserHeight = stairsGenerator.RiserHeightOf(d), // informativo: al cargar se recalcula con la profundidad
                treadDepth = d.profile.treadDepth,
                curveControl1 = d.freeCurvePoints != null && d.freeCurvePoints.Count > 0 ? d.freeCurvePoints[0] : PoolStairsGenerator.FreeCurveStraight[0],
                curveControl2 = d.freeCurvePoints != null && d.freeCurvePoints.Count > 1 ? d.freeCurvePoints[1] : PoolStairsGenerator.FreeCurveStraight[1]
            };
        }
    }
}
