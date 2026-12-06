// Icone do aplicativo (assets\icone\headsetroom.ico), embutido como recurso quando o arquivo existe na hora da compilacao.
using System;
using System.Drawing;
using System.IO;
using System.Reflection;

namespace HeadsetRoom.Interface
{
    public static class IconeApp
    {
        static Icon cache; static bool tentou;

        // null se o .ico nao foi embutido
        public static Icon Carregar()
        {
            if (tentou) return cache;
            tentou = true;
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("HeadsetRoom.headsetroom.ico"))
                {
                    if (s != null) cache = new Icon(s);
                }
            }
            catch (Exception) { cache = null; }
            return cache;
        }
    }
}
