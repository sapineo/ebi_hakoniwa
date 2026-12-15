using EbiHakoniwa.Simulation;
using UnityEngine;
using UnityEngine.UI;

namespace EbiHakoniwa.Presentation
{
    public partial class HakoniwaUIManager
    {
        string _chosen;
        void BuildUpgradeModal()
        {
            _upgradeModal=CreateCenteredModal("UpgradeModal","種族の強化　／　枝は両方とも習得できます",700,500,out _upgradeContent);
            _upgradeModal.SetActive(false);
        }

        void Branch(int x,int y,int width,int height,bool open)
        {
            var line=new GameObject("Link",typeof(RectTransform),typeof(Image)).GetComponent<Image>();
            line.transform.SetParent(_upgradeContent,false);
            line.raycastTarget=false;
            line.color=open?new Color(.5f,1,.77f):new Color(.47f,.61f,.68f);
            line.rectTransform.sizeDelta=new Vector2(width,height);
            At(line,x,y);
        }

        void RefreshUpgradeContent()
        {
            var body=_upgradeContent;
            for(int i=body.childCount-1;i>=0;i--)
            {
                var old=body.GetChild(i).gameObject;
                old.SetActive(false);
                Destroy(old);
            }
            var normal=new Color(.2f,.36f,.55f);
            var gold=new Color(.85f,.53f,.19f);
            var mint=new Color(.2f,.72f,.38f);
            int index=0;
            foreach(var sp in _sim.Config.SpeciesOrder)
            {
                string name=sp.id switch {
                    "black_tiger"=>"黒虎","commander_ebi"=>"指揮官","traffic_ebi"=>"交通",
                    "mama_ebi"=>"まま","carrier_ebi"=>"運搬","explorer_ebi"=>"探検",
                    "sakuraebi"=>"さくら","kurumaebi"=>"くるま","ise_ebi"=>"いせ",_=>sp.name
                };
                if (English) name=T("species."+sp.id);
                var tab=CreateButton(body,name,sp.id==_selectedUpgradeSpecies?gold:normal,61,()=>{
                    _selectedUpgradeSpecies=sp.id;
                    _chosen=null;
                    RefreshUpgradeContent();
                },68);
                tab.GetComponentInChildren<Text>().alignment=TextAnchor.LowerCenter;
                At(tab,3+67*index++,0);
                Icon(tab.transform,_catalog.GetShrimpFrame(sp.id,IsoDirection.SE,ShrimpMotion.Idle,0),43).anchoredPosition=new Vector2(30,10);
            }
            var nodes=_sim.Config.UpgradeOrder.FindAll(n=>n.speciesId==_selectedUpgradeSpecies);
            var root=nodes.Find(n=>n.tier==1);
            if(root==null) return;
            var selected=nodes.Find(n=>n.id==_chosen)??nodes.Find(n=>!_sim.Upgrades.IsUnlocked(n.id))??root;
            var species=_sim.Config.Species[_selectedUpgradeSpecies];
            At(CreateText(body,"Species",(English?EnglishSpecies(species.id).name:species.name)+"  /  "+T("applies"),19,new Color(1,.89f,.65f),655),6,71);
            bool active=_sim.Upgrades.IsUnlocked(root.id);
            Branch(192,202,28,4,active);
            Branch(217,148,4,112,active);
            Branch(219,148,26,4,active);
            Branch(219,256,26,4,active);
            var third=nodes.Find(n=>n.tier==3);
            if(third!=null) Branch(430,148,55,4,_sim.Upgrades.IsUnlocked(third.prerequisiteId));
            int branch=0;
            foreach(var n in nodes)
            {
                int x=n.tier==1?4:n.tier==2?242:480;
                int y=n.tier==1?166:n.tier==2 && branch++>0?220:112;
                bool owned=_sim.Upgrades.IsUnlocked(n.id);
                bool ready=_sim.Upgrades.CanUnlock(_sim,n.id,out _);
                string state=owned?"習得済":ready?"強化可能":_sim.Upgrades.IsUnlocked(n.prerequisiteId)||string.IsNullOrEmpty(n.prerequisiteId)?"資材待ち":"未解放";
                var button=CreateButton(body,T("skill."+n.id)+"\n"+Local(state),n==selected?gold:owned?mint:normal,188,()=>{
                    _chosen=n.id;
                    RefreshUpgradeContent();
                },76);
                At(button,x,y);
                button.GetComponentInChildren<Text>().rectTransform.offsetMin=new Vector2(46,3);
                string art=n.expeditionTimeReductionPct>0 || n.expeditionLoadBonus>0?"bldg_expedition_port":
                    n.specialtyBonus>0?"res_life_crystal":n.buildSpeedBonusPct>0?"bldg_house":
                    n.carryCapacityBonus>0?"res_lumber":n.workSpeedBonusPct>0?"bldg_factory":
                    n.moveSpeedBonusPct>0?"tile_waterway_mask_05":n.staminaDrainReductionPct>0?"res_koromo_flour":"res_life_crystal";
                Icon(button.transform,_catalog.GetStaticSprite(art),42).anchoredPosition=new Vector2(26,0);
            }
            var detail=CreatePanel(body,"Detail",new Color(.14f,.24f,.28f));
            ((RectTransform)detail.transform).sizeDelta=new Vector2(668,122);
            At(detail.transform,2,314);
            bool done=_sim.Upgrades.IsUnlocked(selected.id);
            bool can=_sim.Upgrades.CanUnlock(_sim,selected.id,out var reason);
            if (English) reason=!string.IsNullOrEmpty(selected.prerequisiteId) && !_sim.Upgrades.IsUnlocked(selected.prerequisiteId) ? T("locked")+" • "+T("skill."+selected.prerequisiteId) : T("supplies");
            string status=English ? (done?T("learned"):can?T("ready"):reason) : done?"全員に適用中":can?"強化できます":reason;
            At(CreateText(detail.transform,"Effect",$"<color=#ffdf88>{T("skill."+selected.id)}</color>　{status}\n{T("effect."+selected.id)}\n{T("materials")}　{FormatCost(selected.costs)}",17,Color.white,490,108),14,7);
            var unlock=CreateButton(detail.transform,done?"習得済":"強化する",can?mint:normal,132,()=>{
                if(_sim.Upgrades.TryUnlock(_sim,selected.id,out var error))
                {
                    RefreshTopBar();
                    RefreshUpgradeContent();
                }
                else ShowToast(English?status:error);
            },54);
            unlock.interactable=!done;
            At(unlock,520,34);
        }
    }
}
