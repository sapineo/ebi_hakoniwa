using System;
using System.Collections.Generic;
using EbiHakoniwa.Simulation;

namespace EbiHakoniwa.Presentation
{
    public partial class HakoniwaUIManager
    {
        internal static string ResidentName(ShrimpAgent s)
        {
            if (!English) return s.Name;
            string name=s.Name;
            for(int i=0;i<18;i++)
            {
                string key="name."+i;
                string original=VillageStrings.Original(key);
                if(name.StartsWith(original,StringComparison.Ordinal))
                    return T(key)+name.Substring(original.Length);
            }
            return name;
        }

        static string Recent(List<string> stories,string heading)
        {
            if (stories==null || stories.Count==0) return "";
            string line="\n"+T(heading)+": ";
            int first=Math.Max(0,stories.Count-2);
            for(int i=first;i<stories.Count;i++)
            {
                if (i!=first) line+=" / ";
                string story=stories[i];
                if (!English) { line+=story; continue; }
                int day=story.IndexOf('日');
                if (day>0) line+="Day "+story.Substring(0,day)+" • ";
                string summary="Village life";
                for(int j=0;j<21;j++)
                {
                    string key="story."+j;
                    if (!story.Contains(VillageStrings.Original(key))) continue;
                    summary=T(key);
                    break;
                }
                line+=summary;
            }
            return line;
        }

        string VoyageRecord(string line)
        {
            if (!English) return line;
            int day=line.IndexOf('日');
            string label=day>0?"Day "+line.Substring(0,day)+" • ":"";
            foreach(ExpeditionDirection d in Enum.GetValues(typeof(ExpeditionDirection)))
            {
                if (!line.Contains(ExpeditionSystem.GetDirectionLabel(d))) continue;
                label+=T("route."+d)+" • "+ResourceName(ExpeditionSystem.Specialty(d));
                break;
            }
            return label+(line.Contains(VillageStrings.Original("eReason"))?"\n"+T("eReason")+" • reserve reached":" • Returned");
        }
    }
}
