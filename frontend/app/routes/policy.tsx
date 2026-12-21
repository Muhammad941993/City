// /policy — publishing rules (port of Pages/Policy.cshtml).
import type { Route } from "./+types/policy";
import { pageMeta } from "~/lib/meta";

export function meta({ matches, location }: Route.MetaArgs) {
  const root = matches[0].loaderData;
  if (!root) return [];
  return pageMeta({ ...root, location, title: "سياسة النشر" });
}

export default function Policy({ matches }: Route.ComponentProps) {
  const props = matches[0].loaderData.site.features.properties;
  return (
    <div className="page narrow" style={{ margin: "0 auto" }}>
      <section className="card pad stack">
        <h1>سياسة النشر</h1>
        <ul className="stack" style={{ margin: 0, paddingInlineStart: 20 }}>
          <li>كل إعلان أو مكان بيتراجع قبل النشر، وممكن نتواصل معاك للتأكد من البيانات.</li>
          <li>لازم تكتب بيانات صحيحة: الاسم، الرقم، والمنطقة.</li>
          {props && (
            <>
              <li>لازم توضح إنت مالك العقار ولا سمسار. الإعلان اللي صفته غلط بيتشال.</li>
              <li>السعر لازم يكون السعر الحقيقي المطلوب.</li>
              <li>إعلان العقار بيفضل منشور المدة اللي بتحددها الإدارة (الافتراضي أسبوعين)، وبعدها بيتحذف هو وصوره تلقائيًا. بنفكرك قبل ما يخلص بـ 3 أيام عشان تجدده أو تقولنا إنه اتباع.</li>
            </>
          )}
          <li>رقمك بيظهر للناس بعد النشر بس.</li>
          <li>مينفعش تضيف رقم حد تاني من غير إذنه.</li>
          <li>أي زائر يقدر يبلغ عن رقم غلط أو بيانات فيها مشكلة، وبنراجع كل بلاغ.</li>
          <li>
            <b>لو رقمك اتنشر وانت مش عايزه:</b> افتح صفحة المكان واضغط «طلب حذف الرقم». بنراجع الطلبات دي الأول ونخفي المكان لو الطلب سليم.
          </li>
        </ul>
      </section>
    </div>
  );
}
