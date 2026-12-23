package de.craftos.qa.hintprobe;

import android.app.Instrumentation;
import android.app.UiAutomation;
import android.accessibilityservice.AccessibilityServiceInfo;
import android.graphics.Rect;
import android.os.Bundle;
import android.os.ParcelFileDescriptor;
import android.os.SystemClock;
import android.view.accessibility.AccessibilityNodeInfo;
import android.view.accessibility.AccessibilityWindowInfo;
import java.io.BufferedReader;
import java.io.InputStreamReader;
import java.util.ArrayList;
import java.util.Comparator;
import java.util.List;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

/** Isolated synthetic, self-target QA; no access to app internals, no product signer. */
public final class HintProbe extends Instrumentation {
  private static final String APP = "de.craftos.craftos_mobile";
  private static final String[] NAMES = {"Länge", "Breite", "Höhe"};
  private static final String ERROR = "Maß und Nachkommastellen prüfen.";
  private final StringBuilder evidence = new StringBuilder();
  private UiAutomation ui;
  private String stage = "start";
  private int labels = 0, missing = 0, duplicates = 0, imeObserved = 0, imeEnter = 0;
  private static String text(CharSequence s) { return s == null ? "" : s.toString(); }
  private void require(boolean good) { if (!good) throw new AssertionError(stage); }
  @Override public void onCreate(Bundle args) { super.onCreate(args); start(); }
  @Override public void onStart() {
    Bundle result = new Bundle();
    try {
      ui = getUiAutomation();
      AccessibilityServiceInfo info = ui.getServiceInfo();
      info.flags |= AccessibilityServiceInfo.FLAG_RETRIEVE_INTERACTIVE_WINDOWS;
      ui.setServiceInfo(info);
      stage = "open-measurement"; click("Manuelles Aufmaß");
      stage = "choose-metre"; click("Meter","m");
      stage = "empty-metre"; verify("Meter",new String[]{"","",""},false,-1);
      String[] metres={"4","3","2,5"};
      for(int i=0;i<3;i++) {
        stage="edit-metre-"+i;
        focusField(i);
        ime(i,i==2?6:5);
        setField(i,metres[i]);
      }
      stage="filled-metre"; verify("Meter",metres,false,2);
      stage="native-ime-actions";
      for(int i=0;i<3;i++) {
        focusField(i);
        tryImeEnter(i);
      }
      stage="choose-cm"; click("Zentimeter","cm");
      stage="converted-cm"; verify("Zentimeter",new String[]{"400","300","250"},false,-1);
      stage="invalid-cm"; focusField(0); setField(0,"0");
      verify("Zentimeter",new String[]{"0","300","250"},true,0);
      stage="restore-cm"; setField(0,"400");
      stage="choose-mm"; click("Millimeter","mm");
      stage="converted-mm"; verify("Millimeter",new String[]{"4000","3000","2500"},false,-1);
      stage="closed-contour"; click("Kontur schließen");
      evidence.append("PROBE structural=pass labels=").append(labels)
        .append(" missing=").append(missing).append(" duplicates=").append(duplicates)
        .append(" ime_observed=").append(imeObserved).append(" ime_enter=").append(imeEnter).append(" of=3\n");
      result.putString("stream","\n"+evidence);
      finish(android.app.Activity.RESULT_OK,result);
    } catch (Throwable ignored) {
      // Only fixed stage and checked synthetic evidence; never raw window contents.
      evidence.append("PROBE structural=fail stage=").append(stage).append('\n');
      result.putString("stream","\n"+evidence);
      finish(android.app.Activity.RESULT_CANCELED,result);
    }
  }
  private AccessibilityNodeInfo root() {
    AccessibilityNodeInfo node=ui.getRootInActiveWindow();
    if(node!=null&&APP.equals(text(node.getPackageName()))) return node;
    if(node!=null) node.recycle();
    for(AccessibilityWindowInfo w:ui.getWindows()) {
      AccessibilityNodeInfo r=w.getRoot();
      if(r!=null&&APP.equals(text(r.getPackageName()))) return r;
      if(r!=null) r.recycle();
    }
    return null;
  }
  private void collect(AccessibilityNodeInfo node,List<AccessibilityNodeInfo> list) {
    if(node==null) return;
    list.add(node);
    for(int i=0;i<node.getChildCount();i++) collect(node.getChild(i),list);
  }
  private List<AccessibilityNodeInfo> nodes() {
    List<AccessibilityNodeInfo> list=new ArrayList<>();collect(root(),list);return list;
  }
  private void recycle(List<AccessibilityNodeInfo> list) { for(AccessibilityNodeInfo n:list)n.recycle(); }
  private boolean matches(AccessibilityNodeInfo n,String label) {
    return label.equals(text(n.getText()))||label.equals(text(n.getContentDescription()));
  }
  private boolean edit(AccessibilityNodeInfo n) {
    return "android.widget.EditText".equals(text(n.getClassName()))&&n.isEditable()&&n.isEnabled();
  }
  private static int top(AccessibilityNodeInfo n) { Rect r=new Rect();n.getBoundsInScreen(r);return r.top; }
  private List<AccessibilityNodeInfo> fields(List<AccessibilityNodeInfo> nodes) {
    List<AccessibilityNodeInfo> fields=new ArrayList<>();
    for(AccessibilityNodeInfo n:nodes) if(edit(n)) fields.add(n);
    fields.sort(Comparator.comparingInt(HintProbe::top));
    return fields;
  }
  private boolean ordered(List<AccessibilityNodeInfo> fields) {
    return fields.size()==3&&top(fields.get(0))<top(fields.get(1))&&top(fields.get(1))<top(fields.get(2));
  }
  private void click(String... alternatives) {
    for(int attempt=0;attempt<50;attempt++) {
      List<AccessibilityNodeInfo> list=nodes();
      try {
        for(AccessibilityNodeInfo n:list) for(String label:alternatives)
          if(matches(n,label)&&n.isVisibleToUser()&&n.isEnabled()&&n.performAction(AccessibilityNodeInfo.ACTION_CLICK)) {
            SystemClock.sleep(350);return;
          }
      } finally {recycle(list);}
      SystemClock.sleep(150);
    }
    require(false);
  }
  private void focusField(int index) {
    for(int attempt=0;attempt<40;attempt++) {
      List<AccessibilityNodeInfo> list=nodes();
      try {
        List<AccessibilityNodeInfo> f=fields(list);
        if(ordered(f)) {
          AccessibilityNodeInfo n=f.get(index);
          if(n.isFocused()) return;
          n.performAction(AccessibilityNodeInfo.ACTION_FOCUS);
          n.performAction(AccessibilityNodeInfo.ACTION_CLICK);
        }
      } finally {recycle(list);}
      SystemClock.sleep(200);
    }
    require(false);
  }
  private void setField(int index,String value) {
    for(int attempt=0;attempt<40;attempt++) {
      List<AccessibilityNodeInfo> list=nodes();
      try {
        List<AccessibilityNodeInfo> f=fields(list);
        if(ordered(f)) {
          AccessibilityNodeInfo n=f.get(index);
          Bundle args=new Bundle();
          args.putCharSequence(AccessibilityNodeInfo.ACTION_ARGUMENT_SET_TEXT_CHARSEQUENCE,value);
          if(n.performAction(AccessibilityNodeInfo.ACTION_SET_TEXT,args)) {
            SystemClock.sleep(300);return;
          }
        }
      } finally {recycle(list);}
      SystemClock.sleep(150);
    }
    require(false);
  }
  private static boolean containsLabel(String value,String label) {
    return value.contains(label) || value.replaceAll("[,\\n\\r]+"," ").replaceAll("\\s+"," ").contains(label.replace(",",""));
  }
  private static String channel(String value,String label) {
    return containsLabel(value,label)?"label":value.isEmpty()?"empty":"other";
  }
  private void verify(String unit,String[] expected,boolean invalid,int focused) {
    for(int attempt=0;attempt<40;attempt++) {
      List<AccessibilityNodeInfo> list=nodes();
      try {
        List<AccessibilityNodeInfo> f=fields(list);
        boolean good=ordered(f);
        if(good) for(int i=0;i<3;i++) {
          AccessibilityNodeInfo n=f.get(i);
          String raw=text(n.getText());
          String value=expected[i].isEmpty()&&n.isShowingHintText()?"":raw;
          if(!expected[i].equals(value)||(n.getActions()&AccessibilityNodeInfo.ACTION_SET_TEXT)==0||
             (focused>=0&&n.isFocused()!=(i==focused))) good=false;
        }
        if(!good) { if(attempt==39)evidence.append("FIELD_COUNT=").append(f.size()).append("\n"); }
        else {
          for(int i=0;i<3;i++) {
            AccessibilityNodeInfo n=f.get(i);
            String label=NAMES[i]+", "+unit;
            String h=text(n.getHintText()),d=text(n.getContentDescription());
            AccessibilityNodeInfo l=n.getLabeledBy();
            String linked="";
            if(l!=null) {linked=text(l.getText())+" "+text(l.getContentDescription());l.recycle();}
            String raw=text(n.getText());
            boolean hint=containsLabel(h,label),desc=containsLabel(d,label),link=containsLabel(linked,label);
            boolean shown=n.isShowingHintText()&&containsLabel(raw,label);
            // Android may mirror an identical hint as its empty displayed text.
            // That is one name, not a second accessible label channel.
            int attached=(hint?1:0)+(desc?1:0)+(link?1:0)+(!hint&&shown?1:0);
            labels++;if(attached==0)missing++;if(attached>1)duplicates++;
            boolean error= h.contains(ERROR)||d.contains(ERROR)||text(n.getError()).contains(ERROR);
            evidence.append("FIELD phase=").append(stage).append(" index=").append(i)
                .append(" unit=").append(unit).append(" hint=").append(channel(h,label))
                .append(" desc=").append(channel(d,label)).append(" linked=").append(link?"label":linked.trim().isEmpty()?"empty":"other")
                .append(" showing_hint=").append(shown).append(" value=match focused=").append(n.isFocused())
                .append(" set_text=true attached=").append(attached).append(" error=").append(error)
                .append(" expected_error=").append(invalid&&i==0).append('\n');
          }
          return;
        }
      } finally {recycle(list);}
      SystemClock.sleep(150);
    }
    require(false);
  }
  private Integer editorAction() {
    // The native editor metadata is independently sourced from the system IME
    // service, not inferred from the Flutter widget or the UI XML dump.
    try (BufferedReader reader=new BufferedReader(new InputStreamReader(
             new ParcelFileDescriptor.AutoCloseInputStream(ui.executeShellCommand("dumpsys input_method"))))) {
      StringBuilder buf=new StringBuilder();String line;
      while((line=reader.readLine())!=null&&buf.length()<200000)buf.append(line).append('\n');
      String value=buf.toString();
      int start=value.indexOf("mCurAttribute");
      if(start<0) start=value.indexOf("mCurEditorInfo");
      if(start<0)return null;
      String block=value.substring(start,Math.min(value.length(),start+1400));
      if(!block.contains("packageName="+APP))return null;
      Matcher m=Pattern.compile("imeOptions=0x([0-9a-fA-F]+)").matcher(block);
      return m.find()?(int)(Long.parseLong(m.group(1),16)&255):null;
    } catch(Exception ignored) {return null;}
  }
  private void tryImeEnter(int index) {
    final int action=AccessibilityNodeInfo.AccessibilityAction.ACTION_IME_ENTER.getId();
    boolean exposed=false,accepted=false;
    List<AccessibilityNodeInfo> list=nodes();
    try {
      List<AccessibilityNodeInfo> f=fields(list);
      require(ordered(f));
      AccessibilityNodeInfo n=f.get(index);
      exposed=n.getActionList().stream().anyMatch(a->a.getId()==action);
      if(exposed)accepted=n.performAction(action);
    } finally {recycle(list);}
    if(!exposed) {
      evidence.append("IME_ENTER index=").append(index).append(" result=not_exposed\n");
      return;
    }
    boolean moved=false;
    for(int attempt=0;attempt<30&&accepted;attempt++) {
      list=nodes();
      try {
        List<AccessibilityNodeInfo> f=fields(list);
        if(ordered(f)) {
          moved=index<2?f.get(index+1).isFocused():f.stream().noneMatch(n->n.isFocused());
          if(moved)break;
        }
      } finally {recycle(list);}
      SystemClock.sleep(150);
    }
    evidence.append("IME_ENTER index=").append(index).append(" result=").append(moved?"moved":accepted?"accepted_no_transition":"rejected").append('\n');
    if(moved)imeEnter++;
  }
  private void ime(int field,int expected) {
    Integer action=null;
    for(int attempt=0;attempt<12;attempt++) {
      action=editorAction();
      if(action!=null&&action==expected)break;
      SystemClock.sleep(150);
    }
    if(action!=null)imeObserved++;
    evidence.append("IME index=").append(field).append(" expected=").append(expected)
        .append(" actual=").append(action==null?"unobserved":action.toString()).append('\n');
    if(action!=null)require(action==expected);
  }
}
