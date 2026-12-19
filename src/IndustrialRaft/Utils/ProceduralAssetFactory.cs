using UnityEngine;

namespace IndustrialRaft.Utils
{
    public static class ProceduralAssetFactory
    {
        private static Shader _cachedLitShader;

        public static Shader GetLitShader()
        {
            if (_cachedLitShader != null)
            {
                return _cachedLitShader;
            }

            string[] candidates = new string[]
            {
                "Standard",
                "Universal Render Pipeline/Lit",
                "Legacy Shaders/Diffuse",
                "Sprites/Default"
            };

            for (int i = 0; i < candidates.Length; i++)
            {
                Shader s = Shader.Find(candidates[i]);
                if (s != null)
                {
                    _cachedLitShader = s;
                    return _cachedLitShader;
                }
            }

            // 兜底：从 Unity 内置临时球体提取默认材质的 Shader
            GameObject temp = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Renderer r = temp.GetComponent<Renderer>();
            if (r != null && r.sharedMaterial != null)
            {
                _cachedLitShader = r.sharedMaterial.shader;
            }
            Object.DestroyImmediate(temp);
            return _cachedLitShader;
        }

        public static Material CreateSolidMaterial(string name, Color color, float metallic, float smoothness, Color emission)
        {
            Shader shader = GetLitShader();
            Material mat = new Material(shader);
            mat.name = name;
            mat.color = color;

            if (mat.HasProperty("_Metallic"))
            {
                mat.SetFloat("_Metallic", metallic);
            }
            if (mat.HasProperty("_Glossiness"))
            {
                mat.SetFloat("_Glossiness", smoothness);
            }
            if (emission.maxColorComponent > 0.01f && mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission);
            }
            return mat;
        }

        public static Material CreateTransparentMaterial(string name, Color color, float smoothness, Color emission)
        {
            Material mat = CreateSolidMaterial(name, color, 0.05f, smoothness, emission);
            if (mat.HasProperty("_Mode"))
            {
                mat.SetFloat("_Mode", 3f); // Standard Transparent
            }
            if (mat.HasProperty("_SrcBlend"))
            {
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            }
            if (mat.HasProperty("_DstBlend"))
            {
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            }
            if (mat.HasProperty("_ZWrite"))
            {
                mat.SetInt("_ZWrite", 0);
            }
            mat.DisableKeyword("_ALPHATEST_ON");
            mat.EnableKeyword("_ALPHABLEND_ON");
            mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            mat.renderQueue = 3000;
            return mat;
        }

        public static void SetLayerRecursively(GameObject root, int layer)
        {
            if (root == null)
            {
                return;
            }
            root.layer = layer;
            Transform t = root.transform;
            for (int i = 0; i < t.childCount; i++)
            {
                SetLayerRecursively(t.GetChild(i).gameObject, layer);
            }
        }

        public static Sprite CreateWrenchIcon()
        {
            const int size = 128;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.name = "IR_Icon_Wrench";
            Color bg = new Color(0.14f, 0.18f, 0.24f, 0.92f);
            Color border = new Color(0.95f, 0.68f, 0.16f, 1f);
            Color steel = new Color(0.78f, 0.84f, 0.90f, 1f);
            Color handle = new Color(0.88f, 0.42f, 0.12f, 1f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool isBorder = x < 5 || x >= size - 5 || y < 5 || y >= size - 5;
                    Color c = isBorder ? border : bg;

                    // 对角扳手手柄
                    float dx = x - 64f;
                    float dy = y - 64f;
                    float rotX = dx * 0.7071f + dy * 0.7071f;
                    float rotY = -dx * 0.7071f + dy * 0.7071f;

                    if (Mathf.Abs(rotY) < 9f && rotX > -42f && rotX < 28f)
                    {
                        c = rotX < -8f ? handle : steel;
                    }

                    // 扳手头部 C 型钳口
                    float headDist = Vector2.Distance(new Vector2(rotX, rotY), new Vector2(30f, 0f));
                    if (headDist < 20f && !(rotX > 30f && Mathf.Abs(rotY) < 8f))
                    {
                        c = steel;
                    }

                    // 尾部圆孔
                    float tailDist = Vector2.Distance(new Vector2(rotX, rotY), new Vector2(-38f, 0f));
                    if (tailDist < 10f && tailDist > 4f)
                    {
                        c = steel;
                    }

                    tex.SetPixel(x, y, c);
                }
            }

            tex.Apply();
            return Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        public static Sprite CreateGeneratorIcon()
        {
            const int size = 128;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.name = "IR_Icon_PrototypeGenerator";
            Color bg = new Color(0.12f, 0.16f, 0.20f, 0.92f);
            Color border = new Color(0.22f, 0.78f, 0.92f, 1f);
            Color body = new Color(0.32f, 0.39f, 0.46f, 1f);
            Color rotor = new Color(0.95f, 0.65f, 0.14f, 1f);
            Color led = new Color(0.20f, 0.96f, 0.45f, 1f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool isBorder = x < 5 || x >= size - 5 || y < 5 || y >= size - 5;
                    Color c = isBorder ? border : bg;

                    // 底座
                    if (x >= 20 && x <= 108 && y >= 22 && y <= 38)
                    {
                        c = new Color(0.24f, 0.27f, 0.31f, 1f);
                    }
                    // 机身
                    else if (x >= 28 && x <= 100 && y >= 38 && y <= 92)
                    {
                        c = body;
                    }

                    // 中心转子齿轮
                    float dist = Vector2.Distance(new Vector2(x, y), new Vector2(64f, 66f));
                    if (dist < 22f && dist > 8f)
                    {
                        float angle = Mathf.Atan2(y - 66f, x - 64f);
                        float tooth = Mathf.Sin(angle * 8f);
                        if (dist < 17f || tooth > 0.25f)
                        {
                            c = rotor;
                        }
                    }

                    // 顶部运行指示灯
                    if (x >= 56 && x <= 72 && y >= 95 && y <= 108)
                    {
                        c = led;
                    }

                    tex.SetPixel(x, y, c);
                }
            }

            tex.Apply();
            return Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        public static Sprite CreateCopperWireIcon()
        {
            const int size = 128;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.name = "IR_Icon_CopperWire";
            Color bg = new Color(0.14f, 0.16f, 0.19f, 0.92f);
            Color border = new Color(0.86f, 0.52f, 0.24f, 1f);
            Color blackCable = new Color(0.09f, 0.10f, 0.12f, 1f);
            Color copper = new Color(0.92f, 0.56f, 0.26f, 1f);
            Color redLead = new Color(0.92f, 0.18f, 0.16f, 1f);
            Color blueLead = new Color(0.18f, 0.48f, 0.96f, 1f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool isBorder = x < 5 || x >= size - 5 || y < 5 || y >= size - 5;
                    Color c = isBorder ? border : bg;

                    // 黑色电缆线圈
                    float dist = Vector2.Distance(new Vector2(x, y), new Vector2(64f, 56f));
                    if (dist < 38f && dist > 16f)
                    {
                        c = (dist > 25f && dist < 30f) ? copper : blackCable;
                    }

                    // 顶部伸出的红/蓝双极线头
                    if (y >= 78 && y <= 108)
                    {
                        float t = (y - 78f) / 30f;
                        float redX = Mathf.Lerp(56f, 38f, t);
                        float blueX = Mathf.Lerp(72f, 90f, t);
                        if (Mathf.Abs(x - redX) < 5f)
                        {
                            c = y > 100 ? copper : redLead;
                        }
                        else if (Mathf.Abs(x - blueX) < 5f)
                        {
                            c = y > 100 ? copper : blueLead;
                        }
                    }

                    tex.SetPixel(x, y, c);
                }
            }

            tex.Apply();
            return Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        public static Sprite CreateBatteryBankIcon()
        {
            const int size = 128;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.name = "IR_Icon_BatteryBank";
            Color bg = new Color(0.11f, 0.15f, 0.20f, 0.92f);
            Color border = new Color(0.16f, 0.90f, 0.58f, 1f);
            Color casing = new Color(0.24f, 0.29f, 0.35f, 1f);
            Color terminal = new Color(0.76f, 0.80f, 0.85f, 1f);
            Color barLit = new Color(0.16f, 0.94f, 0.60f, 1f);
            Color barDim = new Color(0.16f, 0.20f, 0.24f, 1f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool isBorder = x < 5 || x >= size - 5 || y < 5 || y >= size - 5;
                    Color c = isBorder ? border : bg;

                    // 顶部两个电极柱
                    if (((x >= 38 && x <= 52) || (x >= 76 && x <= 90)) && y >= 94 && y <= 108)
                    {
                        c = terminal;
                    }
                    // 电池箱主体
                    else if (x >= 26 && x <= 102 && y >= 22 && y <= 94)
                    {
                        c = casing;

                        // 内部 4 段电量灯条
                        if (x >= 38 && x <= 90)
                        {
                            if ((y >= 30 && y <= 40) || (y >= 46 && y <= 56) || (y >= 62 && y <= 72))
                            {
                                c = barLit;
                            }
                            else if (y >= 78 && y <= 86)
                            {
                                c = barDim;
                            }
                        }
                    }

                    tex.SetPixel(x, y, c);
                }
            }

            tex.Apply();
            return Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        public static Sprite CreateIndustrialLampIcon()
        {
            const int size = 128;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.name = "IR_Icon_IndustrialLamp";
            Color bg = new Color(0.10f, 0.14f, 0.19f, 0.92f);
            Color border = new Color(0.98f, 0.78f, 0.28f, 1f);
            Color wood = new Color(0.46f, 0.30f, 0.18f, 1f);
            Color iron = new Color(0.24f, 0.27f, 0.30f, 1f);
            Color enamel = new Color(0.16f, 0.48f, 0.52f, 1f);
            Color glow = new Color(1.0f, 0.86f, 0.42f, 1f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool isBorder = x < 5 || x >= size - 5 || y < 5 || y >= size - 5;
                    Color c = isBorder ? border : bg;

                    // 灯泡暖光晕
                    float glowDist = Vector2.Distance(new Vector2(x, y), new Vector2(78f, 76f));
                    if (!isBorder && glowDist < 34f)
                    {
                        float k = Mathf.Pow(1f - glowDist / 34f, 2f) * 0.55f;
                        c = Color.Lerp(c, glow, k);
                    }

                    // 底部木座
                    if (x >= 26 && x <= 74 && y >= 18 && y <= 30)
                    {
                        c = wood;
                    }
                    // 铸铁立柱
                    if (x >= 40 && x <= 48 && y >= 30 && y <= 100)
                    {
                        c = iron;
                    }
                    // 顶部鹅颈弯管
                    float arcDist = Vector2.Distance(new Vector2(x, y), new Vector2(61f, 96f));
                    if (y >= 94 && arcDist >= 12f && arcDist <= 20f)
                    {
                        c = iron;
                    }
                    // 复古搪瓷宽檐灯罩
                    if (y >= 82 && y <= 96)
                    {
                        float t = (96f - y) / 14f;
                        float halfW = Mathf.Lerp(8f, 24f, t);
                        if (Mathf.Abs(x - 78f) <= halfW)
                        {
                            c = enamel;
                        }
                    }
                    // 发光爱迪生灯泡
                    float bulbDist = Vector2.Distance(new Vector2(x, y), new Vector2(78f, 74f));
                    if (bulbDist < 10f)
                    {
                        c = glow;
                    }

                    tex.SetPixel(x, y, c);
                }
            }

            tex.Apply();
            return Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        public static Sprite CreateElectricEngineIcon()
        {
            const int size = 128;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.name = "IR_Icon_ElectricEngine";
            Color bg = new Color(0.09f, 0.14f, 0.18f, 0.92f);
            Color border = new Color(0.24f, 0.72f, 0.76f, 1f);
            Color wood = new Color(0.48f, 0.31f, 0.18f, 1f);
            Color iron = new Color(0.22f, 0.25f, 0.28f, 1f);
            Color teal = new Color(0.14f, 0.44f, 0.48f, 1f);
            Color copper = new Color(0.84f, 0.46f, 0.20f, 1f);
            Color brass = new Color(0.86f, 0.68f, 0.28f, 1f);
            Color hazard = new Color(0.95f, 0.74f, 0.16f, 1f);

            Vector2 wheelCenter = new Vector2(64f, 66f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool isBorder = x < 5 || x >= size - 5 || y < 5 || y >= size - 5;
                    Color c = isBorder ? border : bg;

                    // 3x3 木质重型底座框架
                    if (x >= 14 && x <= 114 && y >= 18 && y <= 34)
                    {
                        c = wood;
                    }
                    // 底部安全黄警示条
                    if (x >= 18 && x <= 110 && y >= 34 && y <= 40)
                    {
                        c = ((x / 8) % 2 == 0) ? hazard : iron;
                    }

                    // 左/右对称青绿双电机舱
                    if (((x >= 16 && x <= 40) || (x >= 88 && x <= 112)) && y >= 40 && y <= 84)
                    {
                        c = teal;
                        // 铜线圈散热条纹
                        if (y >= 54 && y <= 70 && ((y % 6) < 3))
                        {
                            c = copper;
                        }
                    }

                    // 中央大明轮（圆环 + 8 辐条 + 木桨叶）
                    Vector2 p = new Vector2(x, y) - wheelCenter;
                    float dist = p.magnitude;
                    if (dist >= 22f && dist <= 32f)
                    {
                        c = iron;
                    }
                    if (dist <= 36f && dist >= 10f)
                    {
                        float ang = Mathf.Atan2(p.y, p.x);
                        float sector = Mathf.Abs(Mathf.Sin(ang * 4f));
                        if (sector < 0.22f)
                        {
                            c = dist > 26f ? wood : iron;
                        }
                    }
                    // 明轮中央黄铜轴毂
                    if (dist <= 10f)
                    {
                        c = brass;
                    }

                    // 顶部闪电徽标
                    if (x >= 58 && x <= 70 && y >= 100 && y <= 116)
                    {
                        if ((y >= 108 && x >= 60 && x <= 68) || (y < 108 && x >= 58 && x <= 66))
                        {
                            c = hazard;
                        }
                    }

                    tex.SetPixel(x, y, c);
                }
            }

            tex.Apply();
            return Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        public static Sprite CreateToolChargingStationIcon()
        {
            const int size = 128;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;

            Color bg = new Color(0.08f, 0.14f, 0.19f, 0.96f);
            Color border = new Color(0.20f, 0.86f, 0.96f, 1f);
            Color teal = new Color(0.14f, 0.48f, 0.54f, 1f);
            Color iron = new Color(0.24f, 0.27f, 0.31f, 1f);
            Color wood = new Color(0.56f, 0.36f, 0.20f, 1f);
            Color copper = new Color(0.86f, 0.48f, 0.22f, 1f);
            Color cyan = new Color(0.16f, 0.94f, 1.00f, 1f);
            Color bolt = new Color(1.00f, 0.86f, 0.20f, 1f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool isBorder = x < 5 || x >= size - 5 || y < 5 || y >= size - 5;
                    Color c = isBorder ? border : bg;

                    // 底座与机身机柜
                    if (x >= 22 && x <= 106 && y >= 16 && y <= 24) c = iron;
                    if (x >= 26 && x <= 102 && y >= 24 && y <= 62) c = teal;
                    if (x >= 36 && x <= 92 && y >= 32 && y <= 54 && (y % 6 < 3)) c = iron;

                    // 木质工作台面
                    if (x >= 20 && x <= 108 && y >= 62 && y <= 70) c = wood;

                    // 感应充电槽与双铜线圈
                    if (x >= 36 && x <= 92 && y >= 70 && y <= 76) c = cyan;
                    if (((x >= 26 && x <= 36) || (x >= 92 && x <= 102)) && y >= 70 && y <= 82) c = copper;

                    // 后方仪表背板与 5 格电量条
                    if (x >= 28 && x <= 100 && y >= 82 && y <= 106) c = iron;
                    for (int b = 0; b < 5; b++)
                    {
                        int bx0 = 34 + b * 12;
                        if (x >= bx0 && x <= bx0 + 8 && y >= 88 && y <= 100)
                        {
                            c = (b < 4) ? cyan : bg;
                        }
                    }

                    // 顶部青色信号灯
                    if (x >= 58 && x <= 70 && y >= 106 && y <= 116) c = cyan;

                    // 右下角黄色闪电徽章
                    if (x >= 90 && x <= 112 && y >= 16 && y <= 44)
                    {
                        if ((y >= 30 && x >= 98 && x <= 108) || (y >= 26 && y <= 32 && x >= 94 && x <= 110) || (y < 26 && x >= 96 && x <= 104))
                        {
                            c = bolt;
                        }
                    }

                    tex.SetPixel(x, y, c);
                }
            }

            tex.Apply();
            return Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite CreateOreDustIcon(Color primary, Color highlight, Color dark, Color border)
        {
            const int size = 128;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;

            Color bg = new Color(0.10f, 0.12f, 0.15f, 0.96f);
            Color tray = new Color(0.24f, 0.27f, 0.31f, 1f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool isBorder = x < 5 || x >= size - 5 || y < 5 || y >= size - 5;
                    Color c = isBorder ? border : bg;

                    // 底部金属托盘
                    if (x >= 20 && x <= 108 && y >= 18 && y <= 28)
                    {
                        c = tray;
                    }

                    // 锥形矿粉堆轮廓
                    float dx = Mathf.Abs(x - 64f);
                    float moundTop = 94f - dx * 1.48f;
                    if (y >= 28 && y <= moundTop && dx <= 44f)
                    {
                        // 颗粒噪点纹理
                        int hash = ((x * 73856093) ^ (y * 19349663)) & 31;
                        if (x < 62 && hash < 11)
                        {
                            c = highlight;
                        }
                        else if (x > 66 && hash > 18)
                        {
                            c = dark;
                        }
                        else
                        {
                            c = primary;
                        }
                    }

                    // 飘散的细小晶粒高光
                    if (((x - 32) * (x - 32) + (y - 72) * (y - 72) <= 9)
                        || ((x - 94) * (x - 94) + (y - 68) * (y - 68) <= 9)
                        || ((x - 64) * (x - 64) + (y - 104) * (y - 104) <= 9))
                    {
                        c = highlight;
                    }

                    tex.SetPixel(x, y, c);
                }
            }

            tex.Apply();
            return Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        public static Sprite CreateMetalDustIcon()
        {
            return CreateOreDustIcon(
                new Color(0.64f, 0.68f, 0.74f, 1f),
                new Color(0.88f, 0.92f, 0.96f, 1f),
                new Color(0.36f, 0.40f, 0.46f, 1f),
                new Color(0.70f, 0.76f, 0.84f, 1f));
        }

        public static Sprite CreateCopperDustIcon()
        {
            return CreateOreDustIcon(
                new Color(0.86f, 0.46f, 0.22f, 1f),
                new Color(1.00f, 0.72f, 0.42f, 1f),
                new Color(0.54f, 0.26f, 0.12f, 1f),
                new Color(0.94f, 0.56f, 0.24f, 1f));
        }

        public static Sprite CreateTitaniumDustIcon()
        {
            return CreateOreDustIcon(
                new Color(0.76f, 0.84f, 0.96f, 1f),
                new Color(0.95f, 0.98f, 1.00f, 1f),
                new Color(0.46f, 0.54f, 0.68f, 1f),
                new Color(0.56f, 0.82f, 1.00f, 1f));
        }

        public static Sprite CreateOreCrusherIcon()
        {
            const int size = 128;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;

            Color bg = new Color(0.11f, 0.13f, 0.16f, 0.96f);
            Color border = new Color(0.92f, 0.64f, 0.18f, 1f);
            Color iron = new Color(0.26f, 0.30f, 0.35f, 1f);
            Color steel = new Color(0.72f, 0.77f, 0.82f, 1f);
            Color hazard = new Color(0.96f, 0.72f, 0.16f, 1f);
            Color chute = new Color(0.18f, 0.20f, 0.24f, 1f);

            Vector2 leftRoller = new Vector2(48f, 58f);
            Vector2 rightRoller = new Vector2(80f, 58f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool isBorder = x < 5 || x >= size - 5 || y < 5 || y >= size - 5;
                    Color c = isBorder ? border : bg;

                    // 底座与机身
                    if (x >= 20 && x <= 108 && y >= 16 && y <= 26) c = iron;
                    if (x >= 24 && x <= 104 && y >= 26 && y <= 84) c = chute;

                    // 顶部倒梯形进料漏斗
                    float funnelHalf = 22f + Mathf.Max(0f, (y - 84f)) * 0.95f;
                    if (y >= 84 && y <= 110 && Mathf.Abs(x - 64f) <= funnelHalf)
                    {
                        c = (y >= 104) ? hazard : iron;
                    }

                    // 双对滚破碎齿轮
                    float dL = Vector2.Distance(new Vector2(x, y), leftRoller);
                    float dR = Vector2.Distance(new Vector2(x, y), rightRoller);
                    if (dL <= 15f)
                    {
                        c = (dL <= 5f) ? hazard : steel;
                    }
                    if (dR <= 15f)
                    {
                        c = (dR <= 5f) ? hazard : steel;
                    }

                    // 底部出粉槽
                    if (x >= 44 && x <= 84 && y >= 24 && y <= 38) c = hazard;

                    tex.SetPixel(x, y, c);
                }
            }

            tex.Apply();
            return Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        public static Sprite CreateElectricArcFurnaceIcon()
        {
            const int size = 128;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;

            Color bg = new Color(0.12f, 0.09f, 0.09f, 0.96f);
            Color border = new Color(1.00f, 0.46f, 0.14f, 1f);
            Color iron = new Color(0.24f, 0.26f, 0.30f, 1f);
            Color graphite = new Color(0.42f, 0.46f, 0.52f, 1f);
            Color copper = new Color(0.86f, 0.48f, 0.22f, 1f);
            Color molten = new Color(1.00f, 0.48f, 0.10f, 1f);
            Color core = new Color(1.00f, 0.88f, 0.36f, 1f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool isBorder = x < 5 || x >= size - 5 || y < 5 || y >= size - 5;
                    Color c = isBorder ? border : bg;

                    // 炉体底座与外壳
                    if (x >= 20 && x <= 108 && y >= 16 && y <= 26) c = iron;
                    if (x >= 24 && x <= 104 && y >= 26 && y <= 82) c = iron;
                    if (x >= 26 && x <= 102 && y >= 76 && y <= 82) c = copper;

                    // 中央炽热电弧熔池视窗
                    if (x >= 38 && x <= 90 && y >= 36 && y <= 66)
                    {
                        c = molten;
                        if (x >= 46 && x <= 82 && y >= 42 && y <= 58)
                        {
                            c = core;
                        }
                    }

                    // 顶部三根石墨电弧电极与龙门横梁
                    if (x >= 30 && x <= 98 && y >= 102 && y <= 110) c = copper;
                    if (((x >= 40 && x <= 48) || (x >= 60 && x <= 68) || (x >= 80 && x <= 88))
                        && y >= 78 && y <= 112)
                    {
                        c = graphite;
                    }

                    tex.SetPixel(x, y, c);
                }
            }

            tex.Apply();
            return Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite CreatePurifiedOreDustIcon(Color primary, Color highlight, Color dark, Color border)
        {
            const int size = 128;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;

            Color bg = new Color(0.08f, 0.14f, 0.18f, 0.96f);
            Color tray = new Color(0.22f, 0.34f, 0.42f, 1f);
            Color sparkle = new Color(0.94f, 0.99f, 1.00f, 1f);
            Color cyanRing = new Color(0.24f, 0.90f, 1.00f, 1f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool isBorder = x < 5 || x >= size - 5 || y < 5 || y >= size - 5;
                    bool isInnerGlow = !isBorder && (x < 9 || x >= size - 9 || y < 9 || y >= size - 9);
                    Color c = isBorder ? border : (isInnerGlow ? cyanRing : bg);

                    // 精炼银蓝托盘
                    if (x >= 20 && x <= 108 && y >= 18 && y <= 28)
                    {
                        c = tray;
                    }

                    // 更高更饱满的高纯精矿结晶堆
                    float dx = Mathf.Abs(x - 64f);
                    float moundTop = 100f - dx * 1.46f;
                    if (y >= 28 && y <= moundTop && dx <= 46f)
                    {
                        int hash = ((x * 73856093) ^ (y * 19349663)) & 31;
                        if (hash < 13)
                        {
                            c = highlight;
                        }
                        else if (x > 68 && hash > 22)
                        {
                            c = dark;
                        }
                        else
                        {
                            c = primary;
                        }
                    }

                    // 右上角高纯十字星芒标记（一眼区分普通矿粉与高纯精矿）
                    int sx = x - 94;
                    int sy = y - 94;
                    if ((Mathf.Abs(sx) <= 2 && Mathf.Abs(sy) <= 13)
                        || (Mathf.Abs(sy) <= 2 && Mathf.Abs(sx) <= 13)
                        || (Mathf.Abs(sx) <= 5 && Mathf.Abs(sy) <= 5))
                    {
                        c = sparkle;
                    }

                    tex.SetPixel(x, y, c);
                }
            }

            tex.Apply();
            return Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        public static Sprite CreatePurifiedMetalDustIcon()
        {
            return CreatePurifiedOreDustIcon(
                new Color(0.76f, 0.82f, 0.90f, 1f),
                new Color(0.96f, 0.98f, 1.00f, 1f),
                new Color(0.42f, 0.48f, 0.58f, 1f),
                new Color(0.32f, 0.92f, 1.00f, 1f));
        }

        public static Sprite CreatePurifiedCopperDustIcon()
        {
            return CreatePurifiedOreDustIcon(
                new Color(0.96f, 0.56f, 0.24f, 1f),
                new Color(1.00f, 0.84f, 0.52f, 1f),
                new Color(0.62f, 0.30f, 0.12f, 1f),
                new Color(1.00f, 0.72f, 0.26f, 1f));
        }

        public static Sprite CreatePurifiedTitaniumDustIcon()
        {
            return CreatePurifiedOreDustIcon(
                new Color(0.84f, 0.92f, 1.00f, 1f),
                new Color(1.00f, 1.00f, 1.00f, 1f),
                new Color(0.50f, 0.62f, 0.80f, 1f),
                new Color(0.42f, 0.86f, 1.00f, 1f));
        }

        public static Sprite CreateOreWasherIcon()
        {
            const int size = 128;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;

            Color bg = new Color(0.08f, 0.14f, 0.18f, 0.96f);
            Color border = new Color(0.20f, 0.84f, 0.98f, 1f);
            Color iron = new Color(0.22f, 0.26f, 0.31f, 1f);
            Color teal = new Color(0.14f, 0.44f, 0.54f, 1f);
            Color water = new Color(0.16f, 0.78f, 0.96f, 1f);
            Color foam = new Color(0.76f, 0.96f, 1.00f, 1f);
            Color copper = new Color(0.86f, 0.48f, 0.22f, 1f);
            Color steel = new Color(0.76f, 0.82f, 0.88f, 1f);

            Vector2 drumCenter = new Vector2(64f, 76f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool isBorder = x < 5 || x >= size - 5 || y < 5 || y >= size - 5;
                    Color c = isBorder ? border : bg;

                    // 底座与水洗槽壳体
                    if (x >= 18 && x <= 110 && y >= 16 && y <= 26) c = iron;
                    if (x >= 22 && x <= 106 && y >= 26 && y <= 68) c = teal;

                    // 水洗观察窗与波浪液面
                    if (x >= 32 && x <= 96 && y >= 32 && y <= 62)
                    {
                        float wave = 54f + Mathf.Sin(x * 0.22f) * 3.5f;
                        if (y <= wave)
                        {
                            c = (y >= wave - 3f) ? foam : water;
                        }
                        else
                        {
                            c = bg;
                        }
                    }

                    // 上部磁选转筒与两侧铜线圈
                    float dDrum = Vector2.Distance(new Vector2(x, y), drumCenter);
                    if (dDrum <= 18f)
                    {
                        c = (dDrum <= 6f) ? copper : steel;
                    }
                    if (((x >= 26 && x <= 40) || (x >= 88 && x <= 102)) && y >= 68 && y <= 90)
                    {
                        c = copper;
                    }

                    // 顶部喷淋进水管
                    if (x >= 30 && x <= 98 && y >= 98 && y <= 106) c = iron;
                    if (x >= 58 && x <= 70 && y >= 94 && y <= 108) c = water;

                    tex.SetPixel(x, y, c);
                }
            }

            tex.Apply();
            return Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite CreateElectrolyticCrystalIcon(Color primary, Color highlight, Color dark, Color border)
        {
            const int size = 128;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;

            Color bg = new Color(0.10f, 0.08f, 0.16f, 0.96f);
            Color violetRing = new Color(0.68f, 0.36f, 1.00f, 1f);
            Color bolt = new Color(1.00f, 0.90f, 0.28f, 1f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool isBorder = x < 5 || x >= size - 5 || y < 5 || y >= size - 5;
                    bool isInner = !isBorder && (x < 9 || x >= size - 9 || y < 9 || y >= size - 9);
                    Color c = isBorder ? border : (isInner ? violetRing : bg);

                    // 主六角棱柱晶体（中央）
                    float dxMain = Mathf.Abs(x - 64f);
                    float topMain = 108f - dxMain * 1.15f;
                    float botMain = 22f + dxMain * 0.45f;
                    if (dxMain <= 18f && y >= botMain && y <= topMain)
                    {
                        c = (x < 62) ? highlight : ((x > 70) ? dark : primary);
                    }

                    // 左侧斜生晶簇
                    float lx = (x - 40f) + (y - 54f) * 0.32f;
                    if (Mathf.Abs(lx) <= 11f && y >= 24 && y <= 84)
                    {
                        c = (lx < 0f) ? highlight : primary;
                    }

                    // 右侧斜生晶簇
                    float rx = (x - 88f) - (y - 54f) * 0.32f;
                    if (Mathf.Abs(rx) <= 11f && y >= 24 && y <= 84)
                    {
                        c = (rx > 0f) ? dark : primary;
                    }

                    // 右上角电化学金黄闪电徽标（区分 4x 电解晶与 3x 精矿）
                    if (x >= 88 && x <= 112 && y >= 84 && y <= 114)
                    {
                        if ((y >= 100 && x >= 98 && x <= 108)
                            || (y >= 95 && y <= 102 && x >= 92 && x <= 110)
                            || (y < 95 && x >= 94 && x <= 102))
                        {
                            c = bolt;
                        }
                    }

                    tex.SetPixel(x, y, c);
                }
            }

            tex.Apply();
            return Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        public static Sprite CreateElectrolyticMetalCrystalIcon()
        {
            return CreateElectrolyticCrystalIcon(
                new Color(0.78f, 0.86f, 0.96f, 1f),
                new Color(0.98f, 0.99f, 1.00f, 1f),
                new Color(0.42f, 0.50f, 0.64f, 1f),
                new Color(0.74f, 0.46f, 1.00f, 1f));
        }

        public static Sprite CreateElectrolyticCopperCrystalIcon()
        {
            return CreateElectrolyticCrystalIcon(
                new Color(0.98f, 0.54f, 0.22f, 1f),
                new Color(1.00f, 0.86f, 0.54f, 1f),
                new Color(0.64f, 0.28f, 0.10f, 1f),
                new Color(0.96f, 0.48f, 0.92f, 1f));
        }

        public static Sprite CreateSpongeTitaniumCrystalIcon()
        {
            return CreateElectrolyticCrystalIcon(
                new Color(0.74f, 0.90f, 1.00f, 1f),
                new Color(1.00f, 1.00f, 1.00f, 1f),
                new Color(0.40f, 0.56f, 0.82f, 1f),
                new Color(0.54f, 0.78f, 1.00f, 1f));
        }

        public static Sprite CreateChemicalElectrolyzerIcon()
        {
            const int size = 128;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;

            Color bg = new Color(0.10f, 0.08f, 0.16f, 0.96f);
            Color border = new Color(0.70f, 0.38f, 1.00f, 1f);
            Color iron = new Color(0.22f, 0.24f, 0.30f, 1f);
            Color cobalt = new Color(0.22f, 0.20f, 0.44f, 1f);
            Color plasma = new Color(0.64f, 0.36f, 1.00f, 1f);
            Color glow = new Color(0.86f, 0.70f, 1.00f, 1f);
            Color copper = new Color(0.88f, 0.50f, 0.22f, 1f);
            Color bolt = new Color(1.00f, 0.90f, 0.28f, 1f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool isBorder = x < 5 || x >= size - 5 || y < 5 || y >= size - 5;
                    Color c = isBorder ? border : bg;

                    // 底座与电解槽主壳体
                    if (x >= 18 && x <= 110 && y >= 16 && y <= 26) c = iron;
                    if (x >= 22 && x <= 106 && y >= 26 && y <= 84) c = cobalt;

                    // 中央电解液反应腔视窗
                    if (x >= 32 && x <= 96 && y >= 34 && y <= 76)
                    {
                        c = plasma;
                        if (x >= 40 && x <= 88 && y >= 42 && y <= 68)
                        {
                            c = glow;
                        }
                    }

                    // 4 根垂直阴/阳极电极板插入反应腔
                    if (((x >= 40 && x <= 46) || (x >= 56 && x <= 62) || (x >= 68 && x <= 74) || (x >= 82 && x <= 88))
                        && y >= 46 && y <= 102)
                    {
                        c = iron;
                    }

                    // 顶部直流铜母排与整流器顶罩
                    if (x >= 26 && x <= 102 && y >= 98 && y <= 108) c = copper;
                    if (x >= 44 && x <= 84 && y >= 108 && y <= 116) c = iron;

                    // 中央高压直流闪电徽标
                    if (x >= 56 && x <= 74 && y >= 44 && y <= 68)
                    {
                        if ((y >= 56 && x >= 62 && x <= 70) || (y < 56 && x >= 58 && x <= 66))
                        {
                            c = bolt;
                        }
                    }

                    tex.SetPixel(x, y, c);
                }
            }

            tex.Apply();
            return Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        public static Material CreateLineMaterial(string name, Color color)
        {
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null)
            {
                shader = GetLitShader();
            }
            Material mat = new Material(shader);
            mat.name = name;
            mat.color = color;
            return mat;
        }
    }
}
