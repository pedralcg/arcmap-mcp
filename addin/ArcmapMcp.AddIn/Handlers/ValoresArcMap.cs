using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using ESRI.ArcGIS.Carto;
using ESRI.ArcGIS.Geodatabase;
using Newtonsoft.Json.Linq;

namespace ArcmapMcp.AddIn.Handlers
{
    /// <summary>
    /// Los valores de un renderer de valores únicos son TEXTO, y ArcMap casa cada entidad
    /// comparando ese texto con el valor del campo convertido a texto a su manera: la
    /// conversión de VARIANT de OLE con la configuración regional del usuario. En un
    /// Windows en español un Double 548784.73 es «548784,73».
    ///
    /// Escribirlos con cultura invariante («548784.73») dejaba una capa decimal sin una
    /// sola entidad casada: todo al «resto» o sin dibujar, y la respuesta decía que estaba
    /// bien porque comparaba el texto invariante consigo mismo (H-06, revisión 2026-12-09).
    /// Aquí se convierte con las mismas funciones de oleaut32 que usa la conversión de
    /// VARIANT, para que el texto sea el mismo que el de ArcMap también en fechas.
    /// </summary>
    internal static class ValoresArcMap
    {
        private const int LocaleUserDefault = 0x0400;

        [DllImport("oleaut32.dll")]
        private static extern int VarBstrFromR8(double valor, int lcid, int flags,
            [MarshalAs(UnmanagedType.BStr)] out string salida);

        [DllImport("oleaut32.dll")]
        private static extern int VarBstrFromR4(float valor, int lcid, int flags,
            [MarshalAs(UnmanagedType.BStr)] out string salida);

        [DllImport("oleaut32.dll")]
        private static extern int VarBstrFromDate(double fechaOle, int lcid, int flags,
            [MarshalAs(UnmanagedType.BStr)] out string salida);

        /// <summary>Un valor leído de una fila, como texto que ArcMap reconoce.</summary>
        internal static string Texto(object v)
        {
            if (v == null || v == DBNull.Value)
                return null;
            string s = v as string;
            if (s != null)
                return s;
            string r;
            if (v is double && VarBstrFromR8((double)v, LocaleUserDefault, 0, out r) == 0)
                return r;
            if (v is float && VarBstrFromR4((float)v, LocaleUserDefault, 0, out r) == 0)
                return r;
            if (v is decimal && VarBstrFromR8((double)(decimal)v, LocaleUserDefault, 0, out r) == 0)
                return r;
            if (v is DateTime && VarBstrFromDate(((DateTime)v).ToOADate(), LocaleUserDefault, 0, out r) == 0)
                return r;
            // Enteros, GUID y el resto no llevan separadores: invariante.
            return Convert.ToString(v, CultureInfo.InvariantCulture);
        }

        internal static bool EsDecimal(esriFieldType tipo)
        {
            return tipo == esriFieldType.esriFieldTypeSingle || tipo == esriFieldType.esriFieldTypeDouble;
        }

        internal static bool EsEntero(esriFieldType tipo)
        {
            return tipo == esriFieldType.esriFieldTypeSmallInteger || tipo == esriFieldType.esriFieldTypeInteger
                || tipo == esriFieldType.esriFieldTypeOID;
        }

        /// <summary>Lee un número escrito con coma (el del usuario) o con punto (JSON, un modelo).
        /// Sin separador de miles: «1.234» es uno coma dos, no mil doscientos.</summary>
        internal static bool TryNumero(string s, out double n)
        {
            n = 0;
            if (string.IsNullOrEmpty(s))
                return false;
            const NumberStyles estilo = NumberStyles.Float;
            return double.TryParse(s, estilo, CultureInfo.InvariantCulture, out n)
                || double.TryParse(s, estilo, CultureInfo.CurrentCulture, out n);
        }

        /// <summary>Un valor pedido por el llamante para un campo de ese tipo, como texto de
        /// ArcMap. Un número en JSON (548784.73) o un texto con punto o coma en un campo
        /// decimal se reescriben; en un entero, «3.0» queda «3». Lo que no se entiende como
        /// número se deja tal cual, y no casará: lo dirá la comprobación del dibujo.</summary>
        internal static string Pedido(JToken t, esriFieldType? tipo)
        {
            JValue jv = t as JValue;
            object v = jv != null ? jv.Value : (object)t.ToString();
            if (v == null)
                return null;
            if (tipo == null)
                return v is string ? (string)v : Texto(v);
            double n;
            bool numerico = v is double || v is float || v is decimal || v is long || v is int;
            if (EsDecimal(tipo.Value))
            {
                if (numerico)
                    return Texto(Convert.ToDouble(v, CultureInfo.InvariantCulture));
                if (TryNumero((string)v, out n))
                    return Texto(n);
            }
            else if (EsEntero(tipo.Value))
            {
                if (numerico && Math.Floor(Convert.ToDouble(v, CultureInfo.InvariantCulture)) == Convert.ToDouble(v, CultureInfo.InvariantCulture))
                    return Convert.ToInt64(v, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
                if (v is string && TryNumero((string)v, out n) && Math.Floor(n) == n)
                    return ((long)n).ToString(CultureInfo.InvariantCulture);
            }
            return v is string ? (string)v : Texto(v);
        }

        /// <summary>Valor pedido para un renderer de VARIOS campos: «2019, 548784.73» se parte
        /// por el delimitador y cada parte se trata según el tipo de su campo. Si no salen
        /// tantas partes como campos, se deja tal cual.</summary>
        internal static string PedidoCombinado(JToken t, IList<esriFieldType?> tipos, string delim)
        {
            if (tipos.Count == 1)
                return Pedido(t, tipos[0]);
            JValue jv = t as JValue;
            string s = jv != null && jv.Value != null ? Convert.ToString(jv.Value, CultureInfo.InvariantCulture) : t.ToString();
            string[] partes = s.Split(new[] { delim }, StringSplitOptions.None);
            if (partes.Length != tipos.Count)
                return s;
            for (int i = 0; i < partes.Length; i++)
                partes[i] = Pedido(new JValue(partes[i]), tipos[i]);
            return string.Join(delim, partes);
        }

        /// <summary>Tipo de un campo de la display table, o null si no está.</summary>
        internal static esriFieldType? TipoDe(IFields campos, string campo)
        {
            int i = campos.FindField(campo);
            return i < 0 ? (esriFieldType?)null : campos.get_Field(i).Type;
        }

        /// <summary>
        /// Lo que ArcMap va a DIBUJAR con este renderer, entidad a entidad (SymbolByFeature),
        /// sobre las primeras <paramref name="tope"/> que deja pasar la definition query.
        /// Es la comprobación que no depende de cómo se escribió el texto: si ninguna casa
        /// con su clase, aquí se ve. Devuelve null si no se puede comprobar.
        /// </summary>
        internal static JObject ComprobarDibujo(ILayer lyr, IFeatureRenderer render, int tope)
        {
            IUniqueValueRenderer uvr = render as IUniqueValueRenderer;
            ICursor cursor = null;
            try
            {
                // Antes de dibujar, ArcMap llama a PrepareFilter, que resuelve los campos del
                // renderer contra la tabla. Sin eso, SymbolByFeature puede devolver null para
                // entidades que sí se dibujan (medido el 2026-12-13 con el camino simple).
                IFeatureClass tabla = ((IDisplayTable)lyr).DisplayTable as IFeatureClass;
                if (tabla == null)
                    return null;
                render.PrepareFilter(tabla, new QueryFilterClass());
                cursor = QueryHandlers.CursorDisplayTable(lyr, null, null);
                int total = 0, sinSimbolo = 0, enResto = 0;
                bool completo = true;
                IRow fila;
                while ((fila = cursor.NextRow()) != null)
                {
                    IFeature f = fila as IFeature;
                    if (f == null)
                        return null;
                    if (total >= tope)
                    {
                        completo = false;
                        break;
                    }
                    total++;
                    ESRI.ArcGIS.Display.ISymbol sym = render.get_SymbolByFeature(f);
                    if (sym == null)
                        sinSimbolo++;
                    else if (uvr != null && uvr.UseDefaultSymbol && EsElMismo(sym, uvr.DefaultSymbol))
                        enResto++;
                }
                var r = new JObject
                {
                    ["entidades_comprobadas"] = total,
                    ["con_su_clase"] = total - sinSimbolo - enResto,
                    ["en_resto"] = enResto,
                    ["sin_dibujar"] = sinSimbolo
                };
                if (!completo)
                    r["nota"] = "Solo las primeras " + tope + " entidades.";
                return r;
            }
            catch (Exception)
            {
                return null;
            }
            finally
            {
                if (cursor != null)
                    DataAccess.SoltarCom(cursor);
            }
        }

        /// <summary>SymbolByFeature devuelve una COPIA del símbolo (medido el 2026-12-13: la
        /// identidad COM no casa nunca con DefaultSymbol), así que se compara el contenido. Una
        /// clase con un símbolo idéntico al del resto se cuenta como resto: en el mapa no se
        /// distinguen.</summary>
        private static bool EsElMismo(object a, object b)
        {
            ESRI.ArcGIS.esriSystem.IClone ca = a as ESRI.ArcGIS.esriSystem.IClone;
            ESRI.ArcGIS.esriSystem.IClone cb = b as ESRI.ArcGIS.esriSystem.IClone;
            return ca != null && cb != null && ca.IsEqual(cb);
        }
    }
}
